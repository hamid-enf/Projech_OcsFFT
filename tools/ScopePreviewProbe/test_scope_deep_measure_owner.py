"""Guard DeepMeasure's UI owner boundary (not a WPF dispatcher test)."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCOPE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class DeepMeasureOwner(unittest.TestCase):
    def test_no_data_and_hold_refusal_retire_pending_worker(self):
        body = SCOPE.split('private void OnDeepMeasure(object sender, RoutedEventArgs e)', 1)[1].split('private void ShowDeepResult(', 1)[0]
        self.assertLess(body.index('_deepGeneration++;'), body.index('if (_running && _displayHold)'))
        self.assertLess(body.index('_deepGeneration++;'), body.index('DeepMeasureSummary.Text = "no data'))
        self.assertIn('_deepResultOwned = false;', body)
        self.assertIn('if (generation != _deepGeneration) return;', body)
        self.assertIn('HOLD freezes the display while acquisition continues', body)
        self.assertIn('triggered window snapshot at click', body)
        self.assertIn('rolling buffer snapshot at click', body)

    def test_new_file_or_live_owner_clears_even_completed_rows(self):
        retire = SCOPE.split('private void RetireDeepMeasureForNewOwner()', 1)[1].split('private sealed class DeepRow', 1)[0]
        for needle in ('_deepGeneration++;', '_deepResultOwned = false;', 'DeepMeasureList.ItemsSource = null;', 'DeepMeasureSummary.Text = "DeepMeasure: view changed'):
            self.assertIn(needle, retire)
        file_window = SCOPE.split('private void SetFileMeasurementWindow(double[] view, long retainedStart)', 1)[1].split('private void DrawFileWindowTrace(', 1)[0]
        self.assertLess(file_window.index('RetireDeepMeasureForNewOwner();'), file_window.index('_deepWindow[0] = view;'))
        retire_jobs = SCOPE.split('private void RetireFileViewJobs()', 1)[1].split('private void RetireLazyScan()', 1)[0]
        self.assertIn('RetireDeepMeasureForNewOwner();', retire_jobs)


if __name__ == '__main__':
    unittest.main()
