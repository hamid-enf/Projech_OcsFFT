#!/usr/bin/env python3
"""Source wiring tests; not a Windows, visual or hardware qualification."""
import pathlib
import re
import unittest
import build_package_assets as assets

APP = assets.ROOT / "OcsFFT_Solution/src/OcsFFT.App"


class FamilyContractsSourceTests(unittest.TestCase):
    def test_all_requested_family_keys_are_explicit(self):
        text = (APP / "SelfTest/LibraryFamilyPackageTests.cs").read_text()
        block = text.split("RequiredFamilies={", 1)[1].split("};", 1)[0]
        names = re.findall(r'"([^"]+)"', block)
        self.assertEqual(13, len(names))
        self.assertEqual(len(names), len(set(names)))
        for family in ["Connectors", "Diodes", "Inductors and magnetics", "LEDs", "Lamps and transducers",
                       "Optical isolation", "Regulators and power", "Resistors", "Sensors", "Switches and relays",
                       "Thyristors and protection", "Timers and comparators", "Transistors"]:
            self.assertIn(family, names)

    def test_each_catalog_entry_is_checked_without_first_error_abort(self):
        text = (APP / "SelfTest/LibraryFamilyPackageTests.cs").read_text()
        self.assertIn("new AnalogCatalog().Entries.Where(e=>e.Family==family)", text)
        self.assertIn("foreach(var entry in entries)", text)
        self.assertIn("try { CheckEntry(entry); }", text)
        self.assertIn("catch(Exception error)", text)
        self.assertIn('SelfTestHost.Check(false,"family package entry failed:', text)

    def test_seating_and_safe_fallback_are_not_conflated(self):
        text = (APP / "SelfTest/LibraryFamilyPackageTests.cs").read_text()
        self.assertIn("if(transaction.Seated)", text)
        self.assertIn("ProjectPhysicalSeating.Failure(", text)
        self.assertIn("unseated result invents no pin contacts", text)
        self.assertIn("unseated result invents no electrical wiring", text)
        self.assertIn("NOT proof that the part fits", text)
        self.assertIn("CheckRoundTrip(after,owner,entry)", text)

    def test_real_placement_transactions_are_used(self):
        text = (APP / "SelfTest/LibraryFamilyPackageTests.cs").read_text()
        for call in ["AnalogLibraryPlacement.Prepare(", "BreadboardPlacementSearch.Find(",
                     "NativeProjectInsertion.Prepare(", "ProjectPhysicalSeating.Detach(", "LabScene3D.LibraryPreview("]:
            self.assertIn(call, text)

    def test_runner_cannot_report_visual_or_hardware_certification(self):
        text = (assets.ROOT / "tools/PackageAcceptanceRunner/Program.cs").read_text()
        self.assertIn('manualVisualAcceptance="NOT PERFORMED"', text)
        self.assertIn('manufacturerOrHardwareQualification="NOT CLAIMED"', text)
        self.assertIn('SelfTestHost.RunAll(Console.WriteLine,"Circuit Laboratory")', text)
        self.assertIn("return result.Failed==0?0:1", text)
        self.assertNotIn("--skip", text)

    def test_ci_does_not_publish_other_branches_or_mask_exit_code(self):
        workflow = (assets.ROOT / ".github/workflows/package-contracts.yml").read_text()
        self.assertIn("contents: read", workflow)
        self.assertNotIn("git push", workflow)
        self.assertNotIn("continue-on-error", workflow)
        self.assertEqual(2, workflow.count("exit $LASTEXITCODE"))
        self.assertIn("if: always()", workflow)

    def test_axial_cathode_bands_face_native_pin_two(self):
        for name, material in [("axial-diode", "PLASTIC-WHITE-01"), ("axial-glass-diode", "LED-RED")]:
            finish, points = None, []
            for line in (assets.TARGET / (name + ".obj")).read_text().splitlines():
                if line.startswith("usemtl "):
                    finish = line.split()[1]
                elif line.startswith("v ") and finish == material:
                    points.append(float(line.split()[1]))
            self.assertTrue(points, name)
            self.assertGreater(min(points), 0, name + " cathode band must be on +X")

    def test_previous_cad_battery_has_its_json_namespace(self):
        text = (APP / "SelfTest/PackageAssetVisualTests.cs").read_text()
        self.assertIn("using Enf.OcsFFT.Core.Lab.Analysis;", text)
        text = (APP / "SelfTest/LibraryFamilyPackageTests.cs").read_text()
        self.assertIn("using Enf.OcsFFT.Core.Lab.Analysis;", text)


if __name__ == "__main__":
    unittest.main()
