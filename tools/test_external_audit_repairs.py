"""Source regression guards; not .NET execution."""
from pathlib import Path
import unittest
R=Path(__file__).resolve().parents[1]/'OcsFFT_Solution/src'

class AuditRepairs(unittest.TestCase):
    def test_rewire_validates_before_disconnect(self):
        s=(R/'OcsFFT.Core/Lab/Editing/LabEditor.cs').read_text(encoding='utf-8-sig')
        s=s.split('public EditResult Rewire(',1)[1].split('public EditResult Disconnect(',1)[0]
        self.assertLess(s.index('_graph.Net(netId)==null'),s.index('_graph.Disconnect(pin)'))
        self.assertIn('if(!from.IsEmpty) _graph.Connect(pin,from)',s)
    def test_pin_type_is_checked_before_component_add(self):
        s=(R/'OcsFFT.Core/Lab/Editing/LabEditor.cs').read_text(encoding='utf-8-sig').split('public EditResult Place(',1)[1]
        self.assertLess(s.index('Enum.IsDefined'),s.index('_graph.AddComponent'))
    def test_title_has_one_owned_field(self):
        for name in ['CircuitLabWindow.xaml.cs','CircuitLabWindow.StarterCircuits.cs']:
            s=(R/'OcsFFT.App/Views'/name).read_text(encoding='utf-8-sig')
            self.assertRegex(s,r'Title\s*=\s*_documentTitle')
        s=(R/'OcsFFT.App/Views/CircuitLabWindow.xaml.cs').read_text(encoding='utf-8-sig')
        self.assertIn('_documentTitle=project.Title',s)
    def test_pin_number_is_validated_before_cast(self):
        s=(R/'OcsFFT.Core/Lab/Domain/LabProject.cs').read_text(encoding='utf-8-sig')
        self.assertIn('number!=Math.Truncate(number)',s)
        self.assertIn('number>int.MaxValue',s)
    def test_history_zero_clears_existing_entries(self):
        s=(R/'OcsFFT.Core/History.cs').read_text(encoding='utf-8-sig')
        self.assertIn('_entries.RemoveRange(value,_entries.Count-value)',s)
        self.assertIn('if(Limit==0)',s)
    def test_probe_rewire_refusal_is_reported(self):
        s=(R/'OcsFFT.App/Views/CircuitLabWindow.Workbench.cs').read_text(encoding='utf-8-sig')
        self.assertIn('EditResult tip = _editor.Rewire',s)
        self.assertIn('EditResult reference = _editor.Rewire',s)
        self.assertIn('if (probeProblem != null) StatusLine.Text = probeProblem;',s)
    def test_mna_branch_rows_use_constant_time_position(self):
        s=(R/'OcsFFT.Core/Lab/Solver/MnaAssembler.cs').read_text(encoding='utf-8-sig')
        self.assertNotIn('branches.IndexOf(e)',s)
        self.assertEqual(s.count('BranchPosition(branchPosition'),3)
        self.assertIn('if (!branchPosition.ContainsKey(e)) branchPosition.Add(e, branches.Count);',s)
    def test_mouse_down_reuses_one_pick_result(self):
        s=(R/'OcsFFT.App/Views/CircuitLabWindow.Workbench.cs').read_text(encoding='utf-8-sig')
        self.assertEqual(s.count('pointerHit=_scene.PickAt(point,'),1)
        self.assertIn('PickedObject hit = pointerHitKnown ? pointerHit :',s)
        self.assertIn('if(pointerHitKnown&&!pointerHit.Hit)',s)
    def test_resume_cannot_dispose_busy_worker_source(self):
        s=(R/'OcsFFT.App/Views/CircuitLabWindow.ProjectPhysicalRuntime.cs').read_text()
        self.assertLess(s.index('if(_runtimeBusy)'),s.index('_runtimeCancellation?.Dispose()'))

if __name__=='__main__': unittest.main()
