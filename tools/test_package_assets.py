#!/usr/bin/env python3
"""Portable CAD data tests. These do NOT run WPF or prove UI functionality."""
import hashlib
import json
import math
import pathlib
import re
import unittest
import xml.etree.ElementTree as ET
import build_package_assets as builder

ROOT = builder.ROOT
APP = ROOT / "OcsFFT_Solution/src/OcsFFT.App"


def read_obj(path):
    vertices, faces, finishes = [], [], []
    for line in path.read_text().splitlines():
        fields = line.split()
        if not fields or fields[0] == "#":
            continue
        if fields[0] == "v":
            vertices.append(tuple(map(float, fields[1:])))
        elif fields[0] == "f":
            faces.append(tuple(int(i) - 1 for i in fields[1:]))
        elif fields[0] == "usemtl":
            finishes.append(fields[1])
        else:
            raise AssertionError("Unsupported OBJ instruction: " + fields[0])
    return vertices, faces, finishes


class PackageAssetDataTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.manifest = json.loads((builder.TARGET / "manifest.json").read_text())

    def test_sources_and_outputs_have_recorded_hashes(self):
        for item in self.manifest["assets"]:
            with self.subTest(asset=item["id"]):
                for key, path in [("source_sha256", builder.TARGET / "Source" / item["source"]),
                                  ("obj_sha256", builder.TARGET / (item["id"] + ".obj"))]:
                    self.assertEqual(item[key], hashlib.sha256(path.read_bytes()).hexdigest())

    def test_conversion_is_reproducible(self):
        before = {p.name: p.read_bytes() for p in builder.TARGET.glob("*.obj")}
        old_manifest = (builder.TARGET / "manifest.json").read_bytes()
        builder.build()
        self.assertEqual(old_manifest, (builder.TARGET / "manifest.json").read_bytes())
        self.assertEqual(before, {p.name: p.read_bytes() for p in builder.TARGET.glob("*.obj")})

    def test_all_distinct_real_body_meshes(self):
        self.assertEqual(set(builder.CASES), {a["id"] for a in self.manifest["assets"]})
        self.assertEqual(len(builder.CASES), len({a["obj_sha256"] for a in self.manifest["assets"]}))
        for item in self.manifest["assets"]:
            # The vendor TO-220 body is a deliberately low-poly 58-face
            # moulding; do not add fake triangles to satisfy a count target.
            self.assertGreater(item["triangles"], 48 if item["id"]=="to220-body" else 100)
            self.assertLess(item["triangles"], 10000)
            self.assertLess(item["vertices"], 10000)

    def test_faces_are_valid_and_bounds_are_normalized(self):
        for item in self.manifest["assets"]:
            with self.subTest(asset=item["id"]):
                vertices, faces, _ = read_obj(builder.TARGET / (item["id"] + ".obj"))
                self.assertEqual(item["vertices"], len(vertices))
                self.assertEqual(item["triangles"], len(faces))
                self.assertTrue(all(len(p) == 3 and all(math.isfinite(n) and abs(n) <= .50000001 for n in p) for p in vertices))
                self.assertTrue(all(len(f) == 3 and all(0 <= i < len(vertices) for i in f) for f in faces))
                for axis in range(3):
                    self.assertAlmostEqual(-.5, min(p[axis] for p in vertices))
                    self.assertAlmostEqual(.5, max(p[axis] for p in vertices))

    def test_protruding_vendor_leads_are_not_imported(self):
        for asset, (name, axes) in builder.CASES.items():
            with self.subTest(asset=asset):
                groups, _ = builder.load_source(builder.TARGET / "Source" / name, axes)
                body = [p for m, ps, _ in groups if not m.startswith("PIN-") for p in ps]
                low = [min(p[i] for p in body) for i in range(3)]
                high = [max(p[i] for p in body) for i in range(3)]
                for m, ps, _ in groups:
                    if m.startswith("PIN-"):
                        self.assertTrue(all(low[i]-1e-8 <= p[i] <= high[i]+1e-8 for p in ps for i in range(3)))
                # The nonmetal body has a positive Z base; original vendor
                # terminal tips below the body must not affect normalization.
                self.assertGreaterEqual(low[2], 0)

    def test_retained_body_envelope_at_many_poses(self):
        for item in self.manifest["assets"]:
            vertices, _, _ = read_obj(builder.TARGET / (item["id"] + ".obj"))
            for length, width, height in [(.01,.0065,.004),(.005,.0025,.005),(.02,.01,.015)]:
                for quarter in range(4):
                    angle = quarter * math.pi / 2
                    c, s = math.cos(angle), math.sin(angle)
                    posed = [(.03+p[0]*length*c-p[1]*width*s, -.02+p[0]*length*s+p[1]*width*c, .01+p[2]*height) for p in vertices]
                    expected = (length,width,height) if quarter%2 == 0 else (width,length,height)
                    for axis in range(3):
                        self.assertAlmostEqual(expected[axis], max(p[axis] for p in posed)-min(p[axis] for p in posed), places=10)

    def test_material_and_resource_syntax_matches_loader(self):
        project = ET.parse(APP / "OcsFFT.App.csproj").getroot()
        self.assertTrue(any(n.get("Include") == "Resources/Packages/*.obj" for n in project.iter("EmbeddedResource")))
        self.assertTrue(any(n.text == "Enf.OcsFFT.App.PackageAssets.%(Filename)%(Extension)" for n in project.iter("LogicalName")))
        for item in self.manifest["assets"]:
            for line in (builder.TARGET / (item["id"] + ".obj")).read_text().splitlines():
                fields = line.split()
                if fields[:2] == ["#", "colour"]:
                    self.assertEqual(5, len(fields))
                    self.assertTrue(all(0 <= float(v) <= 1 for v in fields[2:]))

    def test_requested_ic_visuals_always_use_closed_cad(self):
        for name in ["InstrumentationStageVisual", "MuxVisual", "TrackHoldVisual"]:
            text = (APP / "Lab" / (name + ".cs")).read_text()
            self.assertIn("MoldedIcPackageVisual.CreateCad", text)
            self.assertNotIn("if(!cutaway)", text)
            self.assertNotIn("Bond(", text)
            self.assertNotIn("Triangle(", text)
        # Requested timer/comparator family now deliberately uses CAD too.
        self.assertIn("MoldedIcPackageVisual.CreateCad(", (APP / "Lab/GeneralIcVisual.cs").read_text())

    def test_native_and_carrier_previews_share_wrapper(self):
        self.assertIn("BreakoutCarrierVisual.Wrap(entry.PhysicalPart", (APP / "Lab/LabScene3D.LibraryPreview.cs").read_text())
        self.assertIn("BreakoutCarrierVisual.Wrap(project.PhysicalParts.Require(id)", (APP / "Lab/ProjectPhysicalBoardPreview.cs").read_text())

    def test_runtime_has_no_external_asset_loading(self):
        text = (APP / "Lab/PackageAssetLibrary.cs").read_text()
        self.assertIn("GetManifestResourceStream", text)
        for forbidden in ["HttpClient", "WebRequest", "Process.Start", "File.Read", "File.Open", "Assembly.Load"]:
            self.assertNotIn(forbidden, text)
        self.assertIn('fields[0]=="v"', text)
        self.assertIn('fields[0]=="f"', text)
        self.assertIn("Unsupported embedded package OBJ instruction", text)

    def test_all_vendored_licenses_are_retained(self):
        notice = (builder.TARGET / "NOTICE.md").read_text()
        self.assertIn("GPL version 3 or later", notice)
        self.assertIn("exception", notice)
        self.assertTrue((builder.TARGET / "Source/COPYING3").stat().st_size > 30000)
        for name, _ in builder.CASES.values():
            text = (builder.TARGET / "Source" / name).read_text()
            if name.startswith(("TO-", "D_DO-")):
                # These upstream files have no per-file notice; preserve that
                # fact and use the repository-wide CC-BY-SA notice explicitly.
                self.assertIn("repository-wide", notice)
                self.assertIn("CC-BY-SA", (builder.TARGET / "Source/LICENSE-KiCad.md").read_text())
            else:
                self.assertIn("Copyright", text)
                self.assertIn("exception", text)
                if name.startswith(("CP_Axial", "R_Axial")):
                    self.assertIn("CC-BY-SA 4.0", text)
                else:
                    self.assertIn("GNU General Public License", text)
            self.assertIn(name, notice)

    def test_polarity_is_not_inferred_from_cad_shape(self):
        text = (APP / "Lab/PackageExteriorVisual.cs").read_text()
        self.assertIn("Colour(definition),IsPolarized(definition)", text)
        self.assertIn('BodyFinish=="tantalum"', text)
        self.assertIn("double side=positive?-1:1", text)
        loader = (APP / "Lab/PackageAssetLibrary.cs").read_text()
        self.assertIn('finish=="IC-LABEL-01"&&!preservePolarityMarkings', loader)

    def test_app_geometry_battery_is_registered(self):
        self.assertIn("PackageAssetVisualTests.Run", (APP / "App.xaml.cs").read_text())
        text = (APP / "SelfTest/PackageAssetVisualTests.cs").read_text()
        self.assertIn("AssemblyAnalogJson.Write(construction.Analog)==before", text)
        self.assertIn("part.LocalEndpoint", text)
        self.assertIn("bare.WithCarrier()", text)


if __name__ == "__main__":
    unittest.main()
