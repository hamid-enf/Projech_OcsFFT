"""Static wiring guard for mono capture/reference trigger-source identity.

This does not execute WPF or Dispatcher; Core self-test covers the pure gate.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCOPE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def method(start, end):
    return SCOPE.split(start, 1)[1].split(end, 1)[0]


class MonoFileTriggerSource(unittest.TestCase):
    def test_all_mono_file_alignment_paths_use_source_gate(self):
        wrapper = method('private IStreamTrigger BuildMonoFileTrigger(',
                         'private IStreamTrigger BuildFileTrigger(')
        self.assertIn('ScopeFileTriggerSource.Refusal(', wrapper)
        self.assertIn('TrigChannelCombo.SelectedIndex', wrapper)
        self.assertLess(wrapper.index('if (refusal != null)'),
                        wrapper.index('return BuildFileTrigger('))
        full = method('private void DisplayLoadedCapture()', 'private void OnStatusTick(')
        lazy = SCOPE.split('private void StartLazyTriggerScan(', 1)[1][:3500]
        # The reference's comparator now builds on the UI before a worker
        # walks it; DrawReference consumes only the cached identity/result.
        reference = method('private void StartReferenceAlignment(', 'private void DrawReference()')
        for body in (full, lazy, reference):
            self.assertIn('BuildMonoFileTrigger(', body)

    def test_lazy_cache_key_and_immediate_stopped_file_refresh(self):
        fingerprint = method('private string FileTriggerFingerprint()', 'private void BeginLiveView()')
        self.assertIn('TrigChannelCombo.SelectedIndex', fingerprint)
        handler = method('private void OnAcquisitionConfigChanged(', 'private void ApplyTriggerOptionsLive()')
        source_refresh = handler.split('if (ReferenceEquals(sender, TrigChannelCombo))', 1)[1]
        self.assertIn('if (_loadedCapture != null) DisplayLoadedCapture();', source_refresh)
        self.assertIn('else if (_refSamples != null) DrawReference();', source_refresh)
        self.assertIn('if (ReferenceEquals(sender, TrigChannelCombo) && _refSamples != null)', handler)

    def test_search_keeps_shared_comparator_for_real_live_ch2(self):
        search = method('private void StartSearchScan(', 'private sealed class SearchScanResult')
        self.assertIn('BuildFileTrigger(fs, ref parseError)', search)
        self.assertNotIn('BuildMonoFileTrigger(', search)


if __name__ == '__main__':
    unittest.main()
