"""Structural checks for the separate scope numeric/WAV export review.

This guards that the on-screen export calls the tested Core adapter. It is
NOT a WPF render or disk-failure test.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCOPE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
CORE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeWavExport.cs').read_text(encoding='utf-8-sig')


class ScopeNumericWiring(unittest.TestCase):
    def test_wav_uses_common_tail_and_rejects_invalid_time_or_samples(self):
        self.assertIn('ScopeWavExport.TryDepthForFilter(dialog.FilterIndex, out wavDepth)', SCOPE)
        body = SCOPE.split('if (wavSelected)', 1)[1].split('int rows;', 1)[0]
        self.assertIn('ScopeWavExport.Prepare(snapshot, rate, wavDepth)', body)
        self.assertIn('WavFile.Write(path, normalized,', body)
        self.assertNotIn('Math.Abs(snapshot[c][i])', body)
        self.assertIn('int offset = channels[ch].Length - count;', CORE)
        self.assertIn('double.IsNaN(v) || double.IsInfinity(v)', CORE)
        self.assertIn('rateHz != Math.Truncate(rateHz)', CORE)


if __name__ == '__main__':
    unittest.main()
