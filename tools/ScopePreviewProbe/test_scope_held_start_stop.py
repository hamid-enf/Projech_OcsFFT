"""Static boundary checks for LA hold-down vs Scope Run/Single/retries.

The method probe executes Run/Stop and Single; these checks cover the longer
start methods and deferred callbacks without claiming to run WPF or hardware.
"""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] /
          'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def section(start, end):
    return SOURCE.split(start, 1)[1].split(end, 1)[0]


class HeldStartStop(unittest.TestCase):
    def test_manual_stop_precedes_hold_down_refusal(self):
        run = section('private void OnRunStop(', 'private bool RefuseNewRunWhileHeld()')
        self.assertLess(run.index('if (_running)'), run.index('if (RefuseNewRunWhileHeld()) return;'))
        self.assertLess(run.index('Stop("Stopped.");'), run.index('if (RefuseNewRunWhileHeld()) return;'))
        self.assertIn('Workbench.Current.DisabledReason(WorkbenchInstruments.Oscilloscope)',
                      section('private bool RefuseNewRunWhileHeld()', 'private static void SingleStep('))

    def test_single_stops_when_running_but_never_rearms_while_held(self):
        single = section('private void OnSingleCore(', 'private void RestartAfterTeardown(')
        self.assertLess(single.index('if (!_running && RefuseNewRunWhileHeld()) return;'),
                        single.index('RetireLazyScan();'))
        self.assertLess(single.index('Stop(null);'), single.index('if (RefuseNewRunWhileHeld()) return; // a triggered Single'))
        self.assertLess(single.index('if (RefuseNewRunWhileHeld()) return; // a triggered Single'),
                        single.index('RestartAfterTeardown(true);'))

    def test_deferred_run_and_single_recheck_hold_on_delivery(self):
        rolling = section('private void StartRolling()', 'private void StartTriggered(')
        triggered = section('private void StartTriggered(', 'private bool RunSegmentedCapture(')
        for start in (rolling, triggered):
            self.assertLess(start.index('if (RefuseNewRunWhileHeld()) return;'),
                            start.index('DeferStartIfTeardownBusy('))
            self.assertLess(start.index('if (RefuseNewRunWhileHeld()) return;'),
                            start.index('TryBuildSources(out error,'))
        restart = section('private void RestartAfterTeardown(', 'private void EnterZeroChannelIdleRun(')
        self.assertIn('StartTriggered(single);', restart)
        self.assertIn('if (rolling) StartRolling(); else StartTriggered(single);', restart)


if __name__ == '__main__':
    unittest.main()
