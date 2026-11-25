"""Wiring guard for full-rate reference alignment; not a WPF timing test."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def between(a, b):
    return SOURCE.split(a, 1)[1].split(b, 1)[0]


class ReferenceTriggerBackground(unittest.TestCase):
    def test_draw_deduplicates_and_never_walks_reference_samples(self):
        draw = between('private void DrawReference()', 'private void OnDisplayHold(')
        self.assertNotIn('segmented.Feed(', draw)
        self.assertNotIn('ReferenceTriggerScan.FirstHit(', draw)
        for part in ('_refAlignSamples, _refSamples', '_refAlignSeams, _refSeams',
                     '_refAlignFs != _refFs', '_refAlignFingerprint != fingerprint',
                     '(!_refAlignReady && !_refAlignPending)'):
            self.assertIn(part, draw)
        self.assertIn('StartReferenceAlignment(_refSamples, _refSeams, _refFs, fingerprint)', draw)
        self.assertIn('if (_refAlignPending)', draw)
        self.assertIn('ScopeChart.ClearLine(4);', draw)

    def test_worker_owns_feed_and_refuses_stale_delivery(self):
        start = between('private void StartReferenceAlignment(', 'private void DrawReference()')
        self.assertLess(start.index('BuildMonoFileTrigger('), start.index('Task.Run('))
        self.assertIn('ReferenceTriggerScan.FirstHit(samples, trigger, seams, cts.Token)', start)
        self.assertIn('if (generation != _refAlignGeneration) return;', start)
        for part in ('!object.ReferenceEquals(samples, _refSamples)',
                     '!object.ReferenceEquals(seams, _refSeams)',
                     'fingerprint != FileTriggerFingerprint()',
                     'ModeCombo.SelectedIndex != 1',
                     'if (!_displayHold) DrawReference();'):
            self.assertIn(part, start)
        retire = between('private void RetireReferenceRead()', 'private void OnReferenceFile(')
        self.assertIn('RetireReferenceAlignment();', retire)


if __name__ == '__main__':
    unittest.main()
