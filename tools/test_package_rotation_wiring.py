#!/usr/bin/env python3
"""Portable source integration checks; these do NOT execute C# or WPF.

The runtime rotation contracts live in PackageRotationTests and in the
per-entry Windows acceptance suite. Never interpret this file's result as
visual acceptance, successful compilation, or complete catalog motion coverage.
"""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "OcsFFT_Solution/src"
CORE = SRC / "OcsFFT.Core"
APP = SRC / "OcsFFT.App"


def read(base, relative):
    return (base / relative).read_text(encoding="utf-8-sig")


class RotationWiringTests(unittest.TestCase):
    def test_primary_gesture_is_45_degrees_in_both_directions(self):
        text = read(APP, "Views/CircuitLabWindow.Workbench.cs")
        start = text.index("case Key.Space:")
        stop = text.index("case Key.Delete:", start)
        gesture = text[start:stop]
        self.assertIn("case Key.R:", gesture)
        self.assertIn("?-45.0:45.0", gesture)
        self.assertIn("RotateBenchInstrument(turn)", gesture)
        self.assertIn("RotateSelected(turn", gesture)
        self.assertNotIn("90.0", gesture)

    def test_instrument_model_and_serialization_accept_diagonals(self):
        text = read(CORE, "Lab/Domain/BenchInstrumentLayout.cs")
        self.assertIn("delta%45!=0", text)
        self.assertIn("a%45!=0", text)
        self.assertNotIn("%90", text)
        self.assertNotIn("%180", text)
        self.assertIn("Math.Abs(Math.Cos(radians))", text)
        self.assertIn("Math.Abs(Math.Sin(radians))", text)
        motion = read(CORE, "Lab/Editing/BenchInstrumentMotion.cs")
        self.assertIn("degrees%45!=0", motion)
        self.assertIn("Math.Abs(degrees)>360", motion)

    def test_exact_dispatch_keeps_all_authoritative_motion_paths(self):
        text = read(CORE, "Lab/Editing/PackageRotation.cs")
        for entry in ["PhysicalRetainedMotion.Rotate(", "MeasurementOverlayMotion.Rotate(",
                      "NativeRotationDraft.Prepare("]:
            self.assertIn(entry, text)
        self.assertIn("public const double StepDegrees = 45", text)
        self.assertIn("degrees%StepDegrees!=0", text)

    def test_detachment_is_not_automatic_exact_rotation_fallback(self):
        text = read(CORE, "Lab/Editing/PackageRotation.cs")
        exact = text.split("public static ProjectPublicationPlan Exact", 1)[1].split(
            "public static ProjectPublicationPlan ToBench", 1)[0]
        self.assertNotIn("DetachTo(", exact)
        self.assertNotIn("NativeBenchMotion.Prepare(", exact)
        self.assertNotIn("catch(", exact)
        alternate = text.split("public static ProjectPublicationPlan ToBench", 1)[1]
        self.assertIn("source.BreadboardSeats.ContainsOwner(owner)", alternate)
        self.assertIn("PhysicalRetainedMotion.SeatedBoard(source,owner)", alternate)
        self.assertIn("NativeRotationDraft.Prepare(source,owner,0)", alternate)
        self.assertIn("PhysicalRetainedMotion.DetachTo(", alternate)
        self.assertIn("NativeBenchMotion.Prepare(", alternate)
        self.assertNotIn(".Seat(", alternate)
        self.assertNotIn("AddComponent(", alternate)

    def test_detachment_has_finite_search_and_board_guard(self):
        text = read(CORE, "Lab/Editing/PackageRotation.cs")
        self.assertIn("row<9", text)
        self.assertIn("column<9", text)
        self.assertIn("NativeBenchMotion.IsOverBoard(source,pose)", text)
        self.assertIn("after.BreadboardSeats.ContainsOwner(owner)", text)
        self.assertIn("after.Breadboards.TryGetMount(owner,out _)", text)
        self.assertIn("No clear supported bench position", text)

    def test_ui_requires_opt_in_and_rechecks_document(self):
        text = read(APP, "Views/CircuitLabWindow.Workbench.cs")
        offer = text.split("private void OfferDetachedPackageRotation", 1)[1].split(
            "private void RestoreAutomaticCableMode", 1)[0]
        self.assertIn("MessageBoxButton.OKCancel", offer)
        self.assertIn("MessageBoxResult.Cancel", offer)
        confirm = offer.index("MessageBox.Show(")
        stale = offer.index("SnapshotBenchDocument().ToJson()", confirm)
        publish = offer.index("AdoptPhysicalProjectAtomically(", stale)
        self.assertLess(confirm, stale)
        self.assertLess(stale, publish)
        self.assertIn("All actual breadboard contacts", offer)
        self.assertIn("Cancel leaves everything unchanged", offer)
        self.assertIn("RequirePhysicalPublicationIdle();", offer)

    def test_actual_catalog_is_the_family_inventory(self):
        text = read(APP, "SelfTest/LibraryFamilyPackageTests.cs")
        self.assertRegex(text, r"Families=new AnalogCatalog\(\).Entries\s*\.Select\(e=>e.Family\)")
        self.assertIn(".Concat(RequiredFamilies)", text)
        self.assertIn("foreach(var entry in entries)", text)
        self.assertIn("CheckFreeRotation(entry);", text)
        self.assertIn("step<=8", text)
        self.assertIn("new[]{1,-1}", text)
        self.assertIn("PackageRotation.Exact(source,owner,degrees)", text)
        self.assertIn("actual 45-degree motion failed at", text)

    def test_runtime_contract_registration_is_present(self):
        host = read(CORE, "SelfTest/SelfTestHost.cs")
        self.assertIn("PackageRotationTests.Run", host)
        tests = read(CORE, "SelfTest/PackageRotationTests.cs")
        for contract in ["StepPolicy();", "ExplicitDetachment();", "NoImplicitDetachment();",
                         "IndependentCandidates();", "EightHeadings(NativeSource());",
                         "EightHeadings(Project(Adapted()));"]:
            self.assertIn(contract, tests)
        for runner in [APP / "App.xaml.cs", ROOT / "tools/PackageAcceptanceRunner/Program.cs"]:
            self.assertIn("Families", runner.read_text())

    def test_compound_reserves_use_validated_geometry_not_generic_substitutes(self):
        text = read(CORE, "Lab/Editing/NativeCompoundReserve.cs")
        for geometry in ["FilmRollGeometry", "OxideCapacitorGeometry", "DoubleLayerCapacitorGeometry",
                         "WoundInductorGeometry", "ConstructedInductorGeometry", "MechanicalTuningGeometry"]:
            self.assertIn(geometry + ".Create(", text)
        self.assertIn("new TransformerGeometry(construction)", text)
        self.assertIn("TransformerGeometry.RequirePackageEnvelope(construction,footprint)", text)
        self.assertIn("g.ModuleSeriesLink()", text)
        self.assertIn("g.Model[\"stroke\"].Typ", text)
        self.assertIn("PlanarBodyBox.FromLocal(local,pose,role)", text)
        self.assertNotIn("declared-native-package-reserve", text)
        parent = read(CORE, "Lab/Editing/NativeConstructionReserve.cs")
        self.assertIn("NativeCompoundReserve.TryCreate(", parent)
        # Unknown geometry is still rejected rather than gaining a fake cube.
        motion = read(CORE, "Lab/Editing/NativeBenchMotion.cs")
        self.assertIn("if(reserve.Bodies == null)", motion)

    def test_unfiltered_inventory_includes_sources_and_hidden_physical_rows(self):
        text = read(CORE, "SelfTest/AllPackageHeadingTests.cs")
        self.assertIn("foreach(var template in PartLibrary.All)", text)
        self.assertIn("foreach(var descriptor in new ProjectPhysicalCatalog().Entries)", text)
        self.assertNotIn("CircuitLabScope.Includes", text)
        self.assertNotIn("!template.IsSource", text)
        self.assertIn("part.WithCarrier()", text)
        self.assertIn("step<=8", text)
        self.assertIn("int direction=step%2==0?-1:1", text)
        headings = [(1 if step % 2 else -1) * step * 45 % 360 for step in range(1, 9)]
        self.assertEqual(set(headings), set(range(0, 360, 45)))
        self.assertEqual(len(headings), len(set(headings)))
        host = read(CORE, "SelfTest/SelfTestHost.cs")
        self.assertIn("AllPackageHeadingTests.Run", host)
        self.assertIn("NativeCompoundRotationTests.Run", host)

    def test_unfiltered_mesh_contract_is_wired_in_both_windows_entrypoints(self):
        text = read(APP, "SelfTest/AllRetainedExteriorHeadingTests.cs")
        self.assertIn("new ProjectPhysicalCatalog().Entries", text)
        self.assertNotIn("CircuitLabScope.Includes", text)
        self.assertIn("PhysicalAssemblyVisual.Body(part.Construction(),null,null,false)", text)
        self.assertIn("step<8", text)
        self.assertIn("GetApartmentState()==ApartmentState.STA", text)
        for path in [APP / "App.xaml.cs", ROOT / "tools/PackageAcceptanceRunner/Program.cs"]:
            self.assertIn("AllRetainedExteriorHeadingTests", path.read_text())

    def test_help_and_board_step_match_without_relabeling_wire_geometry(self):
        xaml = read(APP, "Views/CircuitLabWindow.xaml")
        ET.fromstring(xaml)
        self.assertIn("part / instrument 45°", xaml)
        self.assertIn("Rotate selected board 45 degrees", xaml)
        # Orthogonal cable routing is still orthogonal: it is not a package
        # heading and must not be relabeled as diagonal by a global replacement.
        self.assertIn("Orthogonal · 90°", xaml)
        self.assertIn("Orthogonal 90°", xaml)
        text = read(APP, "Views/CircuitLabWindow.Workbench.cs")
        board = text.split("private void OnRotateBoard", 1)[1].split("}", 1)[0]
        self.assertIn("Math.PI / 4.0", board)


if __name__ == "__main__":
    unittest.main()
