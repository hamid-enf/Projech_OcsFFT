"""Capture timing belongs to the stored window, not later live decimation.

The method probe checks the three origin formulas; Core self-tests check the
optional session header and the import probe checks history replay wiring.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
CORE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/SessionFile.cs').read_text(encoding='utf-8-sig')


class HistoryTimeOwner(unittest.TestCase):
    def test_live_captures_stamp_once_and_replay_restores_saved_offset(self):
        display = APP.split('private void DisplayTriggered(', 1)[1].split('private void RedrawFrozenRecord()', 1)[0]
        self.assertIn('if (requireRunning) _displayGroupCenterSeconds = TriggeredGroupCentreSeconds();', display)
        self.assertIn('double rangeStart = -preForRange / _activeSampleRate\n                + _displayGroupCenterSeconds;', display)
        self.assertIn('+ _displayGroupCenterSeconds;', display)
        replay = APP.split('private void LoadHistoryEntry(', 1)[1].split('private void OnHistorySelectionChanged(', 1)[0]
        self.assertLess(replay.index('_historyGroupCenters.TryGetValue(entry.Id, out savedCentre)'),
                        replay.index('DisplayTriggered(result, false,'))
        self.assertIn(': 0; // old session/entry', replay)

    def test_redraws_and_sidecars_are_owned_by_capture(self):
        vertical = APP.split('private void RedrawTriggeredVertical()', 1)[1].split('private void ', 1)[0]
        frozen = APP.split('private void RedrawFrozenRecord()', 1)[1].split('private void ', 1)[0]
        self.assertIn('+ _displayGroupCenterSeconds;', vertical)
        self.assertIn('+ _displayGroupCenterSeconds,', frozen)
        self.assertNotIn('+ TriggeredGroupCentreSeconds()', vertical + frozen)
        for name in ('PushSegmentHistory(', 'PushCaptureHistory('):
            section = APP.split('private void ' + name, 1)[1].split('private ', 1)[0]
            self.assertIn('_historyGroupCenters[entry.Id] = TriggeredGroupCentreSeconds();', section)
        self.assertIn('PruneByLiveIds(_historyGroupCenters, live);', APP)
        self.assertEqual(APP.count('_historyGroupCenters.Clear();'), 2)
        self.assertIn('_historyGroupCenters[entry.Id] = capture.GroupCenterSeconds;', APP)
        self.assertIn('GroupCenterSeconds = centre,', APP)

    def test_session_metadata_is_optional_and_validated(self):
        self.assertIn('public double GroupCenterSeconds;', CORE)
        self.assertIn('if (capture.GroupCenterSeconds != 0)', CORE)
        self.assertIn('header["group_center_seconds"] = capture.GroupCenterSeconds;', CORE)
        self.assertIn('entry.TryGetValue("group_center_seconds", out centreRaw)', CORE)
        self.assertIn('if (!ValidGroupCenter(capture.GroupCenterSeconds, capture.SampleRateHz))', CORE)


if __name__ == '__main__':
    unittest.main()
