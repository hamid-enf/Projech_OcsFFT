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

    def test_pwm_entry_points_gate_after_wire_reservation(self):
        root = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport'
        device = (root / 'EnfDevice.cs').read_text(encoding='utf-8-sig')
        encoder = (root / 'EnfDevice.EncoderSync.cs').read_text(encoding='utf-8-sig')
        logic = (root / 'EnfDevice.Logic.cs').read_text(encoding='utf-8-sig')
        gate = device.split('public IDisposable BeginPwmOperation(', 1)[1].split('/// <summary>Run one PWM', 1)[0]
        self.assertLess(gate.index('BeginCommandBatch()'), gate.index('GuardPwmStartLocked()'))
        self.assertIn('expectedEpoch.Value != _pwmSafetyEpoch', gate)
        self.assertIn('if (enable) unchecked { _pwmSafetyEpoch++; }', logic)
        for name, end in [('SetPwm(', 'SetPwmStop('), ('SetPwmPattern(', 'SetPwmPatternStop(')]:
            section = device.split(' ' + name, 1)[1].split(' ' + end, 1)[0]
            self.assertIn('BeginPwmOperation()', section, name)
        self.assertEqual(encoder.count('using (BeginPwmOperation())'), 2)

    def test_ui_retires_queued_work_and_fences_encoder_segments(self):
        source = (VIEWS / 'DigitalScopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
        enc = (VIEWS / 'DigitalScopeWindow.Encoders.cs').read_text(encoding='utf-8-sig')
        motors = (VIEWS / 'DigitalScopeWindow.Motors.cs').read_text(encoding='utf-8-sig')
        retire = source.split('private void RetireOutputWorkForHold()', 1)[1].split('// Status', 1)[0]
        self.assertIn('_patternQueue.RemoveAll(item => item.Value)', retire)
        self.assertIn('_encoderCancel = true', retire)
        self.assertIn('row.LivePending = false', retire)
        self.assertIn('board.BeginPwmOperation(safetyEpoch)', enc)
        self.assertIn('board.CapturePwmSafetyEpoch()', enc)
        self.assertIn('captured.BeginPwmOperation(safetyEpoch)', motors)
        self.assertGreaterEqual(source.count('captured.BeginPwmOperation(safetyEpoch)'), 3)


if __name__ == '__main__':
    unittest.main()
