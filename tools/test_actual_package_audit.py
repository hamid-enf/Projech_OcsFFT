#!/usr/bin/env python3
"""Portable wiring checks only; do not execute .NET, WPF or visual review.

Real per-pose mesh, terminal and image checks are registered in the Windows
runner. This file guards against accidentally bypassing that production path
or labeling unreviewed evidence as acceptance.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "OcsFFT_Solution/src/OcsFFT.App"
CORE = ROOT / "OcsFFT_Solution/src/OcsFFT.Core"


def app(path):
    return (APP / path).read_text(encoding="utf-8-sig")


def core(path):
    return (CORE / path).read_text(encoding="utf-8-sig")


class ActualPackageAuditWiringTests(unittest.TestCase):
    def test_actual_scene_and_library_share_one_placed_component_path(self):
        scene = app("Lab/LabScene3D.cs")
        preview = app("Lab/LabScene3D.LibraryPreview.cs")
        audit = app("Lab/LabScene3D.PackageAudit.cs")
        self.assertIn("AddPlacedComponent(component,placement);", scene)
        self.assertIn("renderer.AddPlacedComponent(component,pose);", preview)
        self.assertIn("renderer.AddPlacedComponent(component,pose);", audit)
        for call in ["TryAddProjectPhysical(component,placement)", "AddComponentBody(component,placement)",
                     "AddPin(component.Id,component.Pins[index].Name,placement,index,component.Pins.Count)",
                     "AddComponentDetails(component,placement)"]:
            self.assertIn(call, audit)

    def test_module_and_reference_artwork_actually_use_pose_heading(self):
        scene = app("Lab/LabScene3D.cs")
        module = scene.split("case FootprintStyle.Module:", 1)[1].split("break;", 1)[0]
        self.assertIn("OrientedPackageBox(place,footprint)", module)
        self.assertNotIn("Box(CentreOf(place)", module)
        marker = scene.split('if(c.Definition.Value=="reference.voltage")', 1)[1].split("return;", 1)[0]
        self.assertIn("StorageLocalPoint(place", marker)
        self.assertNotIn("new Point3D(place.X", marker)

    def test_finish_registration_preserves_existing_terminal_tags(self):
        text = app("Lab/LabScene3D.PackageAudit.cs")
        self.assertIn("int firstHit=_pickables.Count;", text)
        self.assertIn("_pickables.Skip(firstHit)", text)
        self.assertIn("if(known.Add(mesh))", text)
        self.assertIn("new MeshHit(mesh,component.Id,default(PinId))", text)
        self.assertNotIn("_pickables.Clear()", text)

    def test_evidence_uses_nested_world_transforms_and_decoded_pin_names(self):
        text = app("Lab/LabScene3D.PackageAudit.cs")
        self.assertIn("var world=model.Transform.Value;", text)
        self.assertIn("world.Append(parent);", text)
        self.assertIn("Collect(child,world)", text)
        self.assertIn("row.Pin.PinName", text)
        self.assertNotIn("row.Pin.Name", text)
        self.assertIn("mesh.Positions.Select(p=>world.Transform(p))", text)

    def test_actual_render_tests_do_not_rotate_only_one_preview(self):
        text = app("SelfTest/ActualPackageRenderHeadingTests.cs")
        self.assertIn("LabScene3D.InspectActualPackage(source,Owner,pose)", text)
        self.assertIn("step<8", text)
        self.assertIn("rendered.Meshes.All(m=>m.Pickable&&m.Owner==Owner)", text)
        self.assertIn("rendered.TerminalCentres.TryGetValue(name", text)
        self.assertIn("NativeLeadGeometry.Create(", text)
        self.assertIn("foreach(var template in PartLibrary.All)", text)
        self.assertIn("new ProjectPhysicalCatalog().Entries", text)
        self.assertIn("InspectMarker();", text)
        self.assertIn("InspectMeasurementOverlay();", text)

    def test_single_contact_reference_rotation_does_not_move_copper(self):
        text = core("Lab/Editing/ReferenceMarkerMotion.cs")
        rotate = text.split("ProjectPublicationPlan Rotate(", 1)[1].split("ProjectPublicationPlan MoveTo(", 1)[0]
        self.assertIn("component.Pins.Count!=1", rotate)
        self.assertIn("ReferenceMarkerPlacement.Failure(", rotate)
        self.assertIn('RequireOnlySections(new[]{"placements"})', rotate)
        self.assertNotIn("RemoveComponent(", rotate)
        self.assertNotIn(".Seat(", rotate)
        self.assertNotIn("State = null", rotate)
        self.assertNotIn(".Invalidate(", rotate)
        dispatch = core("Lab/Editing/PackageRotation.cs")
        self.assertIn("ReferenceMarkerMotion.Rotate(source,owner,degrees)", dispatch)

    def test_reference_heading_survives_move_and_actual_drop_preview(self):
        text = core("Lab/Editing/ReferenceMarkerMotion.cs")
        self.assertIn("previous.RotationRadians-originalBoard.Placement.RotationRadians", text)
        drop = core("Lab/Editing/ReferenceMarkerDrop.cs")
        self.assertIn("_plan.After().Placements.TryGet(owner,out var accepted)", drop)
        self.assertIn("Destination = accepted;", drop)
        host = core("SelfTest/SelfTestHost.cs")
        self.assertIn("ReferenceMarkerHeadingTests.Run", host)

    def test_capture_is_local_bounded_and_never_overwrites_old_images(self):
        text = app("Lab/PackageRenderEvidence.cs")
        self.assertIn("Directory.EnumerateFileSystemEntries(full).Any()", text)
        self.assertIn("FileMode.CreateNew", text)
        self.assertIn("MaximumRows=12000", text)
        self.assertIn("WebUtility.HtmlEncode", text)
        self.assertNotIn("HttpClient", text)
        self.assertNotIn("WebRequest", text)
        self.assertNotIn("File.Delete(", text)
        self.assertNotIn("Directory.Delete(", text)

    def test_blank_headless_output_is_not_successful_evidence(self):
        text = app("Lab/PackageRenderEvidence.cs")
        self.assertIn("target.Render(surface);", text)
        self.assertIn("RequireVisibleContent(target);", text)
        self.assertIn("bitmap.CopyPixels(", text)
        self.assertIn("if(changed<16)", text)
        self.assertIn("CAPTURE_FAILED", text)
        self.assertIn("EVIDENCE_ONLY_ACCEPTANCE_NOT_ESTABLISHED", text)
        self.assertIn('manualVisualAcceptance="NOT PERFORMED"', text)
        self.assertNotIn('Status="PASSED"', text)

    def test_instrument_body_capture_uses_real_control_identity_and_cable_context(self):
        text = app("Lab/LabScene3D.PackageAudit.cs")
        self.assertIn("renderer.BeginCableRouting(placements)", text)
        self.assertIn("renderer.AddDcSupply(project.Breadboards)", text)
        self.assertIn("renderer.AddSignalGenerator(project.Breadboards)", text)
        self.assertIn("renderer.AddBenchScope(project.Breadboards)", text)
        self.assertIn("tag.JumperId", text)
        supply = app("Lab/LabScene3D.DcSupply.cs")
        self.assertIn("_instrumentBodyMeshes!=null&&_instrumentDrawingId!=null", supply)
        tests = app("SelfTest/ActualInstrumentHeadingTests.cs")
        self.assertIn("step<8", tests)
        self.assertIn("BenchInstrumentPresentationUpdate.TryPrepare(", tests)
        self.assertIn("m.SelectionToken.StartsWith(id", tests)

    def test_windows_entrypoints_and_artifact_collection_include_new_contracts(self):
        production = app("App.xaml.cs")
        runner = (ROOT / "tools/PackageAcceptanceRunner/Program.cs").read_text()
        for name in ["ActualPackageRenderHeadingTests", "ActualInstrumentHeadingTests"]:
            self.assertIn(name, production)
            self.assertIn(name, runner)
        self.assertIn('Invoke(evidence,"Begin",evidenceDirectory)', runner)
        self.assertIn('Invoke(evidence,"Complete")', runner)
        self.assertIn("actualMeshEvidenceDirectory=evidenceDirectory", runner)
        self.assertIn("package-render-evidence/", (ROOT / ".github/workflows/package-contracts.yml").read_text())
        self.assertIn("/package-render-evidence/", (ROOT / ".gitignore").read_text())

    def test_failed_publication_does_not_offer_detachment_or_claim_verified_recovery(self):
        text = app("Views/CircuitLabWindow.Workbench.cs")
        rotate = text.split("private void RotateSelected(", 1)[1].split("private void RestoreAutomaticCableMode", 1)[0]
        self.assertIn("BreadboardPackageRotation.Prepare(source,_lastPicked,degrees,_lastPin)", rotate)
        self.assertNotIn("OfferDetachedPackageRotation", text)
        self.assertIn("if(_physicalDocumentRecoveryRequired)", rotate)
        self.assertIn("recovery is unverified", rotate)
        guard = rotate.index("if(_physicalDocumentRecoveryRequired)")
        retained = rotate.index("original pose, actual contacts and named wiring retained", guard)
        self.assertIn("return;", rotate[guard:retained])

    def test_ray_contracts_call_the_real_wpf_picker(self):
        audit = app("Lab/LabScene3D.PackageAudit.cs")
        self.assertIn("renderer.Pick(new RayHitTestParameters(origin,direction))", audit)
        self.assertIn("_pickRay(origin,direction)", audit)
        package = app("SelfTest/ActualPackageRenderHeadingTests.cs")
        self.assertIn("InspectActualPicking(rendered,label,step)", package)
        self.assertIn("hit.Pin==PinId.Of(Owner,terminal.Key)", package)
        instrument = app("SelfTest/ActualInstrumentHeadingTests.cs")
        self.assertIn("InspectControlPicking(actual,id,step)", instrument)
        self.assertIn("hit.JumperId==token", instrument)

    def test_per_mesh_comparison_is_not_aggregate_bounds_only(self):
        compare = app("Lab/PackageHeadingComparison.cs")
        for token in ["CompareMesh(reference.Meshes[index]", "a.SelectionToken!=b.SelectionToken",
                      "a.TriangleIndices.SequenceEqual(b.TriangleIndices)",
                      "a.TextureCoordinates.SequenceEqual(b.TextureCoordinates)",
                      "a.FrontFinish!=b.FrontFinish||a.BackFinish!=b.BackFinish",
                      "MaximumNearestDistance(pointsA,pointsB,b.TriangleIndices,tolerance)",
                      "MaximumNearestDistance(pointsB,pointsA,a.TriangleIndices,tolerance)"]:
            self.assertIn(token, compare)
        self.assertIn("PackageHeadingComparison.Compare(original,rendered,.00005)",
                      app("SelfTest/ActualPackageRenderHeadingTests.cs"))
        self.assertIn("PackageHeadingComparison.Compare(zero,actual,1e-8)",
                      app("SelfTest/ActualInstrumentHeadingTests.cs"))

    def test_actual_material_snapshot_is_content_based(self):
        audit = app("Lab/LabScene3D.PackageAudit.cs")
        self.assertIn("PackageMaterialSignature.Of(shape.Material)", audit)
        self.assertIn("PackageMaterialSignature.Of(shape.BackMaterial)", audit)
        self.assertIn("mesh.TextureCoordinates.ToArray()", audit)
        signature = app("Lab/PackageMaterialSignature.cs")
        self.assertIn("XamlWriter.Save(material,writer)", signature)
        self.assertIn("if(material.IsFrozen)", signature)
        self.assertIn("SHA256.HashData", signature)
        self.assertNotIn("XamlReader", signature)

    def test_adversarial_comparator_and_finish_contracts_are_registered(self):
        runner = (ROOT / "tools/PackageAcceptanceRunner/Program.cs").read_text()
        host = app("App.xaml.cs")
        for name in ["PackageHeadingComparisonTests", "PackageMaterialSignatureTests"]:
            self.assertIn(name, runner)
            self.assertIn(name + ".Run", host)
        tests = app("SelfTest/PackageHeadingComparisonTests.cs")
        for scenario in ["StationaryDetail", "SymmetricBoundsAreInsufficient", "SwappedPins",
                         "InvalidIndices", "ShrunkDetail", "NegativeCoordinates"]:
            self.assertIn(scenario + "();", tests)

    def test_history_coverage_uses_unfiltered_catalog_and_real_publication(self):
        history = core("SelfTest/PackageHeadingHistoryTests.cs")
        self.assertIn("foreach(var template in PartLibrary.All)", history)
        self.assertIn("foreach(var descriptor in new ProjectPhysicalCatalog().Entries)", history)
        self.assertIn("journal.Undo(workspace.Read,workspace.Publish).RequireAccepted()", history)
        self.assertIn("journal.Redo(workspace.Read,workspace.Publish).RequireAccepted()", history)
        self.assertIn("ProjectPublicationOutcome.NoChange", history)
        self.assertIn("PackageHeadingHistoryTests.Run", core("SelfTest/SelfTestHost.cs"))

    def test_nonthrowing_failed_assertions_are_attached_to_the_exact_png(self):
        evidence = app("Lab/PackageRenderEvidence.cs")
        self.assertIn("AttachChecks(row)", evidence)
        self.assertIn("CAPTURED_WITH_CONTRACT_FAILURES_NOT_REVIEWED", evidence)
        self.assertIn("row.FailedAssertions=checks?.Failed", evidence)
        self.assertIn("row.AssertionFailures", evidence)
        for name in ["ActualPackageRenderHeadingTests", "ActualInstrumentHeadingTests"]:
            tests = app("SelfTest/" + name + ".cs")
            self.assertIn("using var checks=PackagePoseChecks.Begin(", tests)
            self.assertIn("PackagePoseChecks.Record(", tests)
            self.assertIn("SelfTestHost.Check(", tests)
        scopes = app("Lab/PackagePoseChecks.cs")
        self.assertIn("scope.Label!=label||scope.Step!=step", scopes)
        self.assertIn("scope.Failed++", scopes)
        self.assertIn("scope._failures.Count<64", scopes)
        self.assertIn("PackagePoseChecksTests", app("App.xaml.cs"))

    def test_seated_and_manual_actuator_heading_contracts_are_not_omitted(self):
        host = core("SelfTest/SelfTestHost.cs")
        self.assertIn("SeatedPackageHeadingTests.Run", host)
        self.assertIn("PotentiometerHeadingControlTests.Run", host)
        seated = core("SelfTest/SeatedPackageHeadingTests.cs")
        self.assertIn("PackageRotation.ToBench(source,Owner,degrees)", seated)
        self.assertIn("PackageRotation.Exact(source,Owner,degrees)", seated)
        self.assertIn("journal.Undo(workspace.Read,workspace.Publish).RequireAccepted()", seated)
        controls = core("SelfTest/PotentiometerHeadingControlTests.cs")
        self.assertIn("WorkbenchPotentiometerEdit.Prepare(turned,Owner,direction,fine)", controls)
        self.assertIn("NativePoseGeometry.Same(after,pose)", controls)
        self.assertIn("step<8", controls)

    def test_run_identity_does_not_claim_binary_source_or_visual_certification(self):
        text = (ROOT / "tools/PackageAcceptanceRunner/EvidenceRunIdentity.cs").read_text()
        self.assertIn("appBinarySha256=BinaryDigest(app)", text)
        self.assertIn("sourceTreeSha256=sourceDigest", text)
        self.assertIn('binarySourceCorrespondence="NOT INDEPENDENTLY ESTABLISHED"', text)
        self.assertIn("FileAttributes.ReparsePoint", text)
        self.assertIn("UseShellExecute=false", text)
        self.assertIn("process.WaitForExit(5000)", text)
        self.assertNotIn('ArgumentList.Add("push")', text)
        self.assertNotIn("gitWorktreeIsClean=true", text)


if __name__ == "__main__":
    unittest.main()
