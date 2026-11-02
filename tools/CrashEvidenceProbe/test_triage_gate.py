#!/usr/bin/env python3
"""Guard the triage protocol for mutable crash logs; no Windows crash is run."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools import static_checks, triage_log  # noqa: E402

RUNTIME_LOG = """\
22:07:29.149 [INFO ] OcsFFT starting. build R282.486.
22:07:45.409 [DEBUG] first-chance: DllNotFoundException: missing dependency · at Enf.OcsFFT.Core.Fft.FftaNative.FftaCs_Probe()
22:08:12.359 [INFO ] Self-test: passed 5127, failed 0
22:08:54.392 [INFO ] census build=R282.486 wire=LEGACY
"""
COMPILER_ERROR = ("D:\\project\\EnfDevice.cs(32,5): error CS0111: "
                  "member called 'ReadU32' already exists\n")
COMPILER_WARNING = "D:\\project\\EnfDevice.cs(32,5): warning CS0649: field unused\n"
MANAGED_STACK = ("System.NullReferenceException: Object reference not set.\n"
                 "   at Example.Window.OnRateChanged() in D:\\project\\Window.cs:line 30\n")


class TriageEvidenceTests(unittest.TestCase):
    def test_runtime_first_chance_is_not_a_located_fatal_stack(self):
        self.assertFalse(triage_log.has_locatable_evidence(RUNTIME_LOG))
        with mock.patch.object(triage_log, "index_sources", side_effect=AssertionError("unexpected scan")):
            self.assertEqual([], triage_log.triage(RUNTIME_LOG))

    def test_compiler_errors_and_warnings_remain_candidates(self):
        self.assertTrue(triage_log.has_locatable_evidence(COMPILER_ERROR))
        self.assertTrue(triage_log.has_locatable_evidence(COMPILER_WARNING))

    def test_structured_exception_needs_both_exception_and_frame(self):
        self.assertTrue(triage_log.has_locatable_evidence(MANAGED_STACK))
        self.assertFalse(triage_log.has_locatable_evidence(MANAGED_STACK.splitlines()[0]))
        self.assertFalse(triage_log.has_locatable_evidence(MANAGED_STACK.splitlines()[1]))

    def test_unknown_cli_is_quick_and_does_not_claim_a_cause(self):
        with tempfile.TemporaryDirectory(prefix="ocsfft-triage-runtime-") as scratch:
            log = Path(scratch) / "runtime.log"
            log.write_text(RUNTIME_LOG, encoding="utf-8")
            run = subprocess.run([sys.executable, str(ROOT / "tools/triage_log.py"),
                                  str(log), "--quiet"],
                                 capture_output=True, text=True, timeout=10)
        self.assertEqual(0, run.returncode, run.stderr)
        self.assertIn("VERDICT: UNKNOWN", run.stdout)
        self.assertNotIn("VERDICT: STALE", run.stdout)
        self.assertNotIn("VERDICT: LIVE", run.stdout)
        self.assertIn("first-chance", run.stdout)

    def test_r166_accepts_each_honest_verdict_with_its_exit(self):
        for verdict, code in (("UNKNOWN", 0), ("STALE", 0), ("LIVE", 1)):
            with self.subTest(verdict=verdict):
                self.assertEqual([], static_checks.r166_triage_result_problems(
                    code, "VERDICT: " + verdict + " (detail)\n"))

    def test_r166_rejects_missing_invalid_and_inconsistent_protocol(self):
        for output, code in (("no verdict", 0), ("VERDICT: FIXED\n", 0),
                             ("VERDICT: UNKNOWN\n", 2), ("VERDICT: LIVE\n", 0),
                             ("VERDICT: STALE\n", 1)):
            with self.subTest(output=output, code=code):
                self.assertTrue(static_checks.r166_triage_result_problems(code, output))


if __name__ == "__main__":
    unittest.main(verbosity=2)
