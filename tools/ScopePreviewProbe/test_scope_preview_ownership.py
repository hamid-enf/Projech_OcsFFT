"""Source-level guard for the oscilloscope's async .enflog preview lease.

This does not execute a WPF Dispatcher; the Core replay cases exercise
content boundaries, while this guard rejects accidental removal of the
screen-owner checks from the posted success/error paths.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LOGGER = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.ScopeLogger.cs').read_text(encoding='utf-8-sig')
SCOPE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class PreviewOwnershipTests(unittest.TestCase):
    def test_late_success_and_failure_posts_cannot_claim_newer_screen(self):
        open_body = LOGGER.split('private void OnLogOpen(', 1)[1].split('private void ShowScopeSessionPreview(', 1)[0]
        self.assertIn('int generation = ++_logPreviewGeneration;', open_body)
        self.assertLess(open_body.index('int generation = ++_logPreviewGeneration;'),
                        open_body.index('d.ShowDialog(this)'))
        self.assertEqual(2, open_body.count('if (generation != _logPreviewGeneration || _fileZoomPyramidClosed || _logClosePending) return;'))
        self.assertIn('ShowScopeSessionPreview(path, preview, audit);', open_body)
        self.assertIn('LogStatus.Text = "Cannot read session: " + error;', open_body)

    def test_run_single_file_clear_close_and_recording_retire_preview(self):
        file_open = SCOPE.split('private void OnOpenCapture(', 1)[1][:500]
        self.assertLess(file_open.index('_logPreviewGeneration++;'),
                        file_open.index('dialog.ShowDialog(this)'))
        for signature in ('private void OnRunStop(', 'private void OnSingleCore(',
                          'private void OnOpenCapture(', 'private void RetireFileViewJobs('):
            body = SCOPE.split(signature, 1)[1]
            self.assertIn('_logPreviewGeneration++;', body[:2500], signature)
        mode_branch = SCOPE.split('if (ReferenceEquals(sender, ModeCombo))', 1)[1][:220]
        self.assertIn('_logPreviewGeneration++;', mode_branch)
        self.assertIn('_logPreviewGeneration++; // recording intent', LOGGER)
        self.assertIn('_logPreviewGeneration++; // close is not', LOGGER)
        begin_live = SCOPE.split('private void BeginLiveView()', 1)[1][:300]
        self.assertIn('RetireFileViewJobs();', begin_live)
        self.assertIn('RetireFileViewJobs();   // a closed window', SCOPE)


if __name__ == '__main__':
    unittest.main()
