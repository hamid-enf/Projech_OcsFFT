#!/usr/bin/env python3
"""Regression probes for three historical textual guards.

These checks are synthetic and do not replace a C# compiler or a Windows
build. Run from the repository root with python3 tools/CaptureSnapshotProbe/test_static_guards.py.
"""
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools import static_checks as checks  # noqa: E402


class OutParameterGuardTests(unittest.TestCase):
    def check_code(self, text):
        return checks._out_param_problems_for_code(text, "synthetic.cs")

    def test_return_can_forward_out_after_nested_delegate(self):
        text = """class Test {
            int Read(out int value) {
                return Forward(delegate { int n = 1; return n; }, out value);
            }
        }"""
        self.assertEqual([], self.check_code(text))

    def test_out_forward_before_real_return_semicolon(self):
        text = "class Test { int Read(out int value) { return Forward(out value); } }"
        self.assertEqual([], self.check_code(text))

    def test_early_return_before_assignment_is_still_reported(self):
        text = "class Test { int Read(out int value) { if (bad) return 0; value = 1; return value; } }"
        self.assertTrue(self.check_code(text))

    def test_comment_does_not_count_as_out_assignment(self):
        text = "class Test { int Read(out int value) { /* out value */ return 0; } }"
        self.assertTrue(self.check_code(text))


class StreamSharingGuardTests(unittest.TestCase):
    OPEN = ("new FileStream(path, FileMode.Open, FileAccess.Read, "
            "FileShare.Read | FileShare.Write, 1 << 16);")

    def test_consolidated_read_helpers_are_accepted(self):
        self.assertEqual([], checks._capture_file_read_sharing_problems(self.OPEN * 3))

    def test_each_unshared_read_is_reported(self):
        opens = [self.OPEN] * 3
        for i in range(3):
            changed = opens[:]
            changed[i] = changed[i].replace(" | FileShare.Write", "")
            with self.subTest(reader=i):
                self.assertTrue(checks._capture_file_read_sharing_problems("\n".join(changed)))

    def test_comments_cannot_supply_missing_read_opens(self):
        text = self.OPEN * 2 + "/* " + self.OPEN * 4 + " */"
        self.assertTrue(checks._capture_file_read_sharing_problems(text))

    def test_unclosed_constructor_is_reported(self):
        self.assertTrue(checks._capture_file_read_sharing_problems(self.OPEN * 3 + "new FileStream("))


class FrameworkTypeGuardTests(unittest.TestCase):
    def test_framework_stream_reader_is_not_a_repo_type_mashup(self):
        text = """class StreamSimulatorTests {} class CaptureRangeReader {}
            class DualChannelSource {} class SignalRecipe {}
            class Test { void Run() { StreamReader reader = null; DualChannelRecipe bad = null; } }
        """
        with tempfile.TemporaryDirectory(prefix="enf-static-probe-") as directory:
            source = Path(directory, "Synthetic.cs")
            source.write_text(text, encoding="utf-8")
            with patch.object(checks, "iter_files", return_value=[str(source)]):
                problems = checks.check_type_mashups()
        self.assertFalse(any("StreamReader" in p for p in problems), problems)
        self.assertTrue(any("DualChannelRecipe" in p for p in problems), problems)


if __name__ == "__main__":
    suite = unittest.defaultTestLoader.loadTestsFromModule(sys.modules[__name__])
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    if result.wasSuccessful() and result.testsRun == 9:
        print("CAPTURE STATIC GUARD PROBES PASS: 9/9")
        sys.exit(0)
    print("CAPTURE STATIC GUARD PROBES FAIL")
    sys.exit(1)
