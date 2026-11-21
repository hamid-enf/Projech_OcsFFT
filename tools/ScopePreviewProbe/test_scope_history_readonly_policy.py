"""History replay may refresh visible measurements but not live event ledgers.

The companion probes execute the App event hooks, the real mask policy and
Core RunningMeasurements with a previous live frequency counter.
"""
import unittest
from pathlib import Path

APP = (Path(__file__).resolve().parents[2] /
       'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class HistoryReadOnly(unittest.TestCase):
    def test_replay_is_a_new_meter_epoch_but_not_an_acquisition(self):
        display = APP.split('private void DisplayTriggered(', 1)[1].split('private void RedrawFrozenRecord()', 1)[0]
        self.assertIn('if (requireRunning) _measurements[ch].ResetRecord();', display)
        self.assertIn('else _measurements[ch].Reset();', display)
        self.assertIn('_measurements[ch].Add(window);', display)
        stats = display.split('// trend point means.', 1)[1].split('int preForRange', 1)[0]
        self.assertIn('if (requireRunning)', stats)
        self.assertLess(stats.index('if (requireRunning)'), stats.index('_acqStats[ch].Add('))
        self.assertLess(stats.index('if (requireRunning)'), stats.index('_trendRing[ch].Add('))
        self.assertIn('if (display == 0) DrawMask();', display)

    def test_mask_verdict_visible_but_actions_only_while_running(self):
        mask = APP.split('private void DrawMask(', 1)[1].split(
            'private MaskActionSettings CurrentMaskActionSettings()', 1)[0]
        self.assertIn('WaveformMaskResult result = mask.Evaluate(window, _activeSampleRate, _lastWindowT0);', mask)
        self.assertIn('if (_running) FeedMaskVerdict(ch, verdict);', mask)
        action = APP.split('private void FeedMaskVerdict(', 1)[1].split(
            'private string SaveMaskFailCapture(', 1)[0]
        self.assertIn('_maskPolicy.Feed(', action)
        self.assertIn('SaveMaskFailCapture(', action)
        self.assertIn('_maskEvents.Add(', action)


if __name__ == '__main__':
    unittest.main()
