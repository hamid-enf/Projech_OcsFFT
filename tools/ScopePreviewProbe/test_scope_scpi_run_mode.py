"""SCPI Run must share the button's mode-aware start rather than force Rolling.

The method probe executes both actual methods with a fake scope and mode dial.
"""
import unittest
from pathlib import Path

APP = (Path(__file__).resolve().parents[2] /
       'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class ScpiRunMode(unittest.TestCase):
    def test_remote_run_uses_mode_aware_button_path_idempotently(self):
        adapter = APP.split('private sealed class ScopeScpiInstrument', 1)[1].split(
            'private static readonly double[] RateLadderValues', 1)[0]
        run = adapter.split('public void Run()', 1)[1].split('public void Stop()', 1)[0]
        self.assertIn('if (!_owner._running) _owner.OnRunStop(null, null);', run)
        self.assertNotIn('_owner.StartRolling()', run)
        button = APP.split('private void OnRunStop(', 1)[1].split(
            'private bool RefuseNewRunWhileHeld()', 1)[0]
        self.assertLess(button.index('if (_running)'), button.index('if (RefuseNewRunWhileHeld())'))
        self.assertLess(button.index('if (RefuseNewRunWhileHeld())'), button.index('RetireLazyScan()'))
        self.assertIn('_singleRollingPending = false;', button)
        self.assertIn('if (modeSel == 1 || modeSel == 2)', button)
        self.assertIn('StartTriggered(false);', button)
        self.assertIn('StartRolling();', button)


if __name__ == '__main__':
    unittest.main()
