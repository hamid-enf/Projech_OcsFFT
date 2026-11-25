"""Guard the owner-thread wiring; Core self-tests exercise the atomic ticket.

Not a real WPF dispatcher or TCP socket timing test.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MAIN = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs').read_text(encoding='utf-8-sig')
SCOPE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class ScpiOwnerWiring(unittest.TestCase):
    def test_expired_command_cannot_bind_instrument_or_execute(self):
        body = MAIN.split('private string ExecuteScpiOnOwner(string line)', 1)[1].split('private Enf.OcsFFT.App.Views.OscilloscopeWindow ActiveScopeWindow()', 1)[0]
        self.assertLess(body.index('if (!ticket.TryBegin()) return;'), body.index('ActiveScopeWindow();'))
        self.assertLess(body.index('if (!ticket.TryBegin()) return;'), body.index('_scpiServerEngine.Execute(line)'))
        self.assertIn('if (!op.Task.Wait(TimeSpan.FromSeconds(2.0)))', body)
        self.assertIn('bool cancelled = ticket.CancelPending();', body)
        self.assertIn('ticket.CancelPending();', body.split('catch (Exception)', 1)[1])

    def test_scpi_frequency_uses_retained_view_clock(self):
        body = SCOPE.split('private double MeasurementRateHz()', 1)[1].split('private sealed class AveragingDecimator', 1)[0]
        self.assertIn('ScopeMeasurementClock.Retained(!_running && _loadedCapture != null,', body)
        scpi = SCOPE.split('private sealed class ScopeScpiInstrument', 1)[1].split('private static readonly double[] RateLadderValues', 1)[0]
        self.assertIn('double fs = _owner.MeasurementRateHz();', scpi)
        self.assertNotIn('_owner._running ? _owner.MeasurementRateHz() : _owner.SelectedSampleRate()', scpi)


if __name__ == '__main__':
    unittest.main()
