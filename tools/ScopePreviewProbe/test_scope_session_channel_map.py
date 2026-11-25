"""Ensure session import validates App trace mapping before mutating state.

The companion method probe runs real Save/Load and the actual App handler.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class SessionChannelMapping(unittest.TestCase):
    def test_app_refuses_unsupported_or_colliding_channels_before_mutating_workbench(self):
        mapper = APP.split('private int[] MapSessionChannels(', 1)[1].split(
            'private void OnOpenSession(', 1)[0]
        self.assertIn('channels > _sources.Length', mapper)
        self.assertIn('number > _sources.Length', mapper)
        self.assertIn('if (used[target])', mapper)
        self.assertIn('throw new InvalidDataException(', mapper)
        handler = APP.split('private void OnOpenSession(', 1)[1].split(
            'private SessionDocument BuildSessionDocument(', 1)[0]
        self.assertLess(handler.index('SessionFile.Load(dialog.FileName)'),
                        handler.index('MapSessionChannels(capture)'))
        self.assertLess(handler.index('MapSessionChannels(capture)'),
                        handler.index('ApplySessionConfig(document.Config)'))
        self.assertLess(handler.index('MapSessionChannels(capture)'), handler.index('_history.Clear()'))
        self.assertIn('int[] map = sessionMaps[captureIndex];', handler)
        self.assertNotIn('Math.Min(c, 3)', handler)
        replay = APP.split('private void LoadHistoryEntry(', 1)[1].split(
            'private void OnHistorySelectionChanged(', 1)[0]
        self.assertIn('windows[ch] = entry.Channels[i];', replay)


if __name__ == '__main__':
    unittest.main()
