#!/usr/bin/env python3
"""Regression checks for the deliberately retained Scope Tap compatibility APIs.

The census normally scans the whole product; these tiny synthetic call graphs
check its fixpoint without compiling or changing any product source.
"""
import importlib.util
import os
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
TAP = "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs"


def load(name):
    path = ROOT / "tools" / "mirrors" / (name + ".py")
    spec = importlib.util.spec_from_file_location(name, str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class CompatibilityCensusTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.first = load("mirror_r282u")
        cls.second = load("mirror_r282v")

    def test_exemptions_are_limited_to_the_two_tap_apis(self):
        for name in ("TryFeedChunk", "TryFeedTriggeredWindow"):
            self.assertIn(("M", "TapHub", name), self.first.WHITELIST)
            self.assertTrue(self.second.is_exempt("T", TAP, name))
            self.assertFalse(self.second.is_exempt("T", "other/ScopeTapHub.cs", name))
            self.assertFalse(self.second.is_exempt("C", TAP, name))
            self.assertNotIn(("M", "Scope", name), self.first.WHITELIST)

    def test_retained_apis_are_exercised_by_the_real_hub_probe(self):
        cases = (ROOT / "tools/MsoFreshCaptureProbe/ProducerChecks.cs").read_text(encoding="utf-8-sig")
        self.assertIn("ScopeTapHub.TryFeedChunk(", cases)
        self.assertIn("ScopeTapHub.TryFeedTriggeredWindow(", cases)

    def test_public_logic_read_exemption_is_exact_and_exercised(self):
        logic = "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs"
        self.assertTrue(self.second.is_exempt("T", logic, "ReadLogicBlock"))
        self.assertTrue(self.second.is_exempt("T", logic.replace("/", "\\"), "ReadLogicBlock"))
        self.assertFalse(self.second.is_exempt("C", logic, "ReadLogicBlock"))
        self.assertFalse(self.second.is_exempt("T", "elsewhere/EnfDevice.Logic.cs", "ReadLogicBlock"))
        self.assertFalse(self.second.is_exempt("T", logic, "UnrelatedRead"))
        cases = (ROOT / "tools/LogicRecordIntegrityProbe/Program.cs").read_text(encoding="utf-8-sig")
        self.assertIn("dev.ReadLogicBlock(0, 35)", cases)
        self.assertIn("public direct block read retains its explicit parameter error", cases)

    def graph_findings(self, remove_exemption=False):
        module = self.second
        path = str(ROOT / TAP)
        text = (
            "public static void TryFeedChunk() { PublishChunk(); }\n"
            "private static void PublishChunk() { }\n"
            "private static void NeverCalled() { }\n"
        )
        methods = []
        for name in ("TryFeedChunk", "PublishChunk", "NeverCalled"):
            start = text.index(name + "(")
            declaration = text.rfind("\n", 0, start) + 1
            left = text.index("{", start)
            right = text.index("}", left) + 1
            methods.append((path, name, declaration, (left, right)))
        previous = (module.STRIPPED, module.ALL_XAML, module.collect_methods,
                    module.TAP_COMPAT_METHODS)
        try:
            module.STRIPPED = {path: text}
            module.ALL_XAML = ""
            module.collect_methods = lambda: methods
            module.TAP_COMPAT_METHODS = dict(module.TAP_COMPAT_METHODS)
            if remove_exemption:
                module.TAP_COMPAT_METHODS.pop((TAP, "TryFeedChunk"), None)
            return {name for _file, name, _line in module.census_transitive()}
        finally:
            (module.STRIPPED, module.ALL_XAML, module.collect_methods,
             module.TAP_COMPAT_METHODS) = previous

    def test_exempt_root_keeps_its_helper_but_not_unrelated_dead_code(self):
        self.assertEqual({"NeverCalled"}, self.graph_findings())

    def test_removing_the_exemption_reveals_the_entire_dead_chain(self):
        self.assertEqual({"TryFeedChunk", "PublishChunk", "NeverCalled"},
                         self.graph_findings(remove_exemption=True))

    def test_exemption_paths_accept_windows_separators_only_for_the_same_file(self):
        windows_tap = TAP.replace("/", "\\")
        self.assertTrue(self.second.is_exempt("T", windows_tap, "TryFeedChunk"))
        self.assertFalse(self.second.is_exempt("T", os.path.join("elsewhere", "ScopeTapHub.cs"),
                                               "TryFeedChunk"))


if __name__ == "__main__":
    unittest.main()
