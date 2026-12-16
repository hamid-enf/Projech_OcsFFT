"""Portable regression wiring checks, not Windows execution or timing results."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'


class ReportedPackageRegressions(unittest.TestCase):
    def test_drum_append_target_is_a_mutable_deep_clone(self):
        text = (APP / 'Lab/LabScene3D.PhysicalWinding.cs').read_text()
        self.assertIn('48,TuningWorld(pose,0,0,0)).Clone()', text)
        self.assertIn('AppendMesh(drum,', text)

    def test_empty_open_coil_placeholder_is_not_published_as_a_mesh(self):
        text = (APP / 'Lab/LabScene3D.cs').read_text()
        start = text.index('if(construction!=null) mesh=ConstructedInductorBody')
        end = text.index('_scene.Children.Add(model)', start)
        self.assertIn('if(mesh.Positions.Count==0||mesh.TriangleIndices.Count==0) return;', text[start:end])
        self.assertIn('AddComponentDetails(component,placement)', (APP / 'Lab/LabScene3D.PackageAudit.cs').read_text())

    def test_visible_pads_get_named_pin_identity_not_only_hidden_tip(self):
        visual = (APP / 'Lab/AssemblyAnalogVisual.cs').read_text()
        self.assertIn('PhysicalTerminalVisualIdentity.Bind(group.Children[index],pin.Id)', visual)
        self.assertIn('firstTerminalMesh=group.Children.Count', visual)
        scene = (APP / 'Lab/LabScene3D.ProjectPhysical.cs').read_text()
        self.assertIn('PhysicalTerminalVisualIdentity.Pin(geometry)', scene)
        self.assertIn('pin==null?default(PinId):PinId.Of(id,pin)', scene)
        # The true endpoints and exterior geometry have not been relocated.
        self.assertIn('Sphere(.00055,8,end)', scene)

    def test_45_is_not_in_invalid_angle_fixture(self):
        text = (CORE / 'SelfTest/InstrumentMotionBoundaryTests.cs').read_text()
        values = text.split('private static void InvalidAngles()', 1)[1].split('foreach(double bad in new[] {', 1)[1].split('}', 1)[0].split(',')
        self.assertNotIn('45', values)
        self.assertIn('22.5', values)

    def test_nonfinite_pose_fixture_bypasses_constructor_deliberately(self):
        text = (APP / 'SelfTest/PackageHeadingComparisonTests.cs').read_text()
        self.assertIn('new Placement {X=double.NaN}', text)
        self.assertNotIn('new Placement(double.NaN', text)

    def test_valid_net_ids_are_independent_of_terminal_punctuation(self):
        text = (APP / 'SelfTest/PackageAssetVisualTests.cs').read_text()
        self.assertIn('new NetId("cad.pin."+(pinIndex++))', text)
        self.assertIn('PinId.Of(owner,name)', text)
        self.assertNotIn('new NetId("cad.pin."+name)', text)

    def test_compact_ui_keeps_all_failures_and_does_not_filter_cases(self):
        text = (APP / 'Dialogs/SelfTestWindow.xaml.cs').read_text(encoding='utf-8-sig')
        self.assertIn('!verbosePasses&&line.StartsWith("  [PASS] "', text)
        self.assertIn('compactPasses%1000', text)
        self.assertIn('SelfTestHost.RunAll', text)
        self.assertIn('VerbosePassCheck.IsEnabled=true', text)
        xaml = (APP / 'Dialogs/SelfTestWindow.xaml').read_text()
        self.assertIn('Log each passed assertion (slower)', xaml)

    def test_history_retains_all_catalog_rows_without_repeating_every_pose_journal(self):
        text = (CORE / 'SelfTest/PackageHeadingHistoryTests.cs').read_text()
        self.assertIn('nativeCycle?8:1', text)
        self.assertIn('retainedCycle?8:1', text)
        self.assertIn('step<=steps', text)
        self.assertIn('journal.Undo', text)
        self.assertIn('journal.Redo', text)
        self.assertIn('foreach(var template in PartLibrary.All)', text)
        self.assertIn('foreach(var descriptor in new ProjectPhysicalCatalog().Entries)', text)

    def test_solid_finish_fast_path_preserves_material_and_brush_properties(self):
        text = (APP / 'Lab/PackageMaterialSignature.cs').read_text()
        for prop in ['diffuse.AmbientColor', 'diffuse.Color', 'emissive.Color', 'specular.SpecularPower',
                     'solid.Opacity', 'solid.Color', 'solid.Transform.Value', 'solid.RelativeTransform.Value']:
            self.assertIn(prop, text)
        self.assertIn('XamlWriter.Save(material,writer)', text)
        self.assertIn('brush.HasAnimatedProperties', text)


if __name__ == '__main__':
    unittest.main()
