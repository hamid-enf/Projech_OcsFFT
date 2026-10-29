#!/usr/bin/env python3
"""Mutation checks for the selected reference-lifecycle textual guard.

Synthetic only; not a C# compiler, WPF, a Windows build or hardware.
"""
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
sys.path.insert(0, str(ROOT / "tools" / "CaptureGapProbe"))
from check_scope_stub import extract_method  # noqa: E402
from tools import static_checks as checks  # noqa: E402

CORE = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.cs"
SCOPE = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
REGISTRY = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs"
RUNNER = ROOT / "tools/ReferenceLifecycleProbe/Program.cs"


class LifecycleGuardTests(unittest.TestCase):
    def check_mutation(self, path, signature, old, new):
        text = path.read_text(encoding="utf-8-sig")
        if signature:
            body = extract_method(text, signature)
            self.assertEqual(1, body.count(old), (signature, old))
            text = text.replace(body, body.replace(old, new, 1), 1)
        else:
            self.assertEqual(1, text.count(old), old)
            text = text.replace(old, new, 1)
        original = checks.read_text

        def replacement(current):
            if Path(current).resolve() == path.resolve():
                return text.encode("utf-8")
            return original(current)

        with patch.object(checks, "read_text", side_effect=replacement):
            self.assertTrue(checks.check_reference_lifecycle_wiring(), (signature, old))

    def test_current_contract(self):
        self.assertEqual([], checks.check_reference_lifecycle_wiring())

    def test_payload_cancellation(self):
        self.check_mutation(CORE, "private static CaptureData LoadCore(",
                            "ReadFill(stream, chunk, 0, take, token)", "ReadFill(stream, chunk, 0, take)")

    def test_observed_owner(self):
        self.check_mutation(CORE, "private static CaptureData LoadCore(",
                            "RequireExpectedHeader(expected, new CaptureHeaderInfo", "SkipExpectedHeader(expected, new CaptureHeaderInfo")

    def test_bound_before_allocation(self):
        self.check_mutation(CORE, "private static CaptureData LoadCore(",
                            "if (countToRead > maxSamples)", "if (false)")

    def test_checksum_is_required(self):
        self.check_mutation(CORE, "private static CaptureData LoadCore(", "hash.ToString(", "FakeHash(")

    def test_checked_api_requires_expected(self):
        self.check_mutation(CORE, "public static CaptureData LoadBoundedChecked(",
                            'if (expected == null) throw new ArgumentNullException("expected");', "")

    def test_reference_worker_reads_header(self):
        self.check_mutation(SCOPE, "private void OnReferenceFile(", "CaptureFile.ReadHeader(refPath)", "OtherRead(refPath)")

    def test_pending_click_cancels(self):
        self.check_mutation(SCOPE, "private void OnReferenceFile(", "if (_refReadPending)", "if (false)")

    def test_full_reader_checked(self):
        self.check_mutation(SCOPE, "private void OnReferenceFile(", "CaptureFile.LoadBoundedChecked(", "CaptureFile.LoadBounded(")

    def test_sparse_reader_checked(self):
        self.check_mutation(SCOPE, "private void OnReferenceFile(", "CaptureFile.LoadGapAwareDecimatedChecked(", "CaptureFile.LoadDecimated(")

    def test_retirement_cancels(self):
        self.check_mutation(SCOPE, "private void RetireReferenceRead()", "old.Cancel();", "old.Dispose();")

    def test_clear_cancels(self):
        self.check_mutation(SCOPE, "private void OnClear(", "RetireReferenceRead();", "")

    def test_close_cancels(self):
        self.check_mutation(SCOPE, "private void OnWindowClosed(", "RetireReferenceRead();", "")

    def test_dispose_gate(self):
        self.check_mutation(SCOPE, "private void OnReferenceFile(",
                            "lock (_refReadCtsGate)\n                    {", "if (true)\n                    {")

    def test_stale_delivery(self):
        self.check_mutation(SCOPE, "private void OnReferenceFile(",
                            "if (generation != _refReadGeneration)", "if (false)")

    def test_core_registry(self):
        self.check_mutation(REGISTRY, None, 'RunCase("Reference lifecycle read integrity", ReferenceLifecycleIntegrityTests.Run);', "")

    def test_runner_minimum(self):
        self.check_mutation(RUNNER, None, "coreMinimum = { 9, 6, 5, 0, 0, 0, 0, 0 }",
                            "coreMinimum = { 0, 0, 0, 0, 0, 0, 0, 0 }")


if __name__ == "__main__":
    result = unittest.TextTestRunner(verbosity=2).run(unittest.defaultTestLoader.loadTestsFromModule(sys.modules[__name__]))
    if result.wasSuccessful() and result.testsRun == 17:
        print("REFERENCE STATIC GUARD PROBES PASS: 17/17")
        sys.exit(0)
    print("REFERENCE STATIC GUARD PROBES FAIL")
    sys.exit(1)
