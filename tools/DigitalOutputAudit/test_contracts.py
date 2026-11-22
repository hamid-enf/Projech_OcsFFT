"""Source-level guards only; these do not replace a WPF or hardware test."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
VIEWS = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'


class DigitalOutputContracts(unittest.TestCase):
    def test_preview_cache_includes_the_dead_time_used_by_level(self):
        source = (VIEWS / 'DigitalScopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
        sig = source.split('private string PreviewSignature()', 1)[1].split('private void RenderPreview()', 1)[0]
        level = source.split('private bool PreviewLevel(', 1)[1].split('// Apply (the wire)', 1)[0]
        self.assertIn('r.Group.HasPair ? GroupDtg(r.Group) : 0', sig)
        self.assertIn('row.Group.HasPair', level)
        self.assertIn('GroupDtg(row.Group)', level)

    def test_generic_dc_brake_does_not_issue_full_forward(self):
        source = (VIEWS / 'DigitalScopeWindow.Motors.cs').read_text(encoding='utf-8-sig')
        brake = source.split('var brake = new Button', 1)[1].split('rel.Click +=', 1)[0]
        self.assertIn('IsEnabled = false', brake)
        self.assertNotIn('brake.Click', brake)
        self.assertNotIn('SendDc(', brake)


if __name__ == '__main__':
    unittest.main()
