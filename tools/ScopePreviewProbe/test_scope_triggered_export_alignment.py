"""Source boundary checks for triggered multi-channel export refusal.

A separate CoreCLR probe executes CollectExportChannels and the real CSV writer.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
CORE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeExport.cs').read_text(encoding='utf-8-sig')


class TriggeredExportAlignment(unittest.TestCase):
    def test_refusal_before_any_export_format_is_selected(self):
        method = APP.split('private double[][] CollectExportChannels(', 1)[1].split(
            'private void OnExportData(', 1)[0]
        triggered = method.split('if (anyWindow && _triggerMode)', 1)[1].split(
            'else\n            {', 1)[0]
        self.assertIn('window.Length != channels[0].Length', triggered)
        self.assertIn('_frozenPre[ch] - _frozenDrawnStart[ch]', triggered)
        self.assertIn('preOut != firstPreOut', triggered)
        self.assertIn('names = new string[0];', triggered)
        self.assertIn('return new double[0][];', triggered)
        self.assertLess(triggered.index('window.Length != channels[0].Length'),
                        triggered.index('channels.Add(window);'))
        export = APP.split('private void OnExportData(', 1)[1].split(
            'private void RetireReferenceRead()', 1)[0]
        self.assertLess(export.index('CollectExportChannels('), export.index('dialog.ShowDialog(this)'))
        self.assertLess(export.index('if (channels.Length == 0)'), export.index('dialog.ShowDialog(this)'))

    def test_writer_does_end_alignment_not_trigger_index_alignment(self):
        csv = CORE.split('public static void WriteCsv(', 1)[1].split(
            'public static string ToJson(', 1)[0]
        self.assertIn('channels[c][channels[c].Length - rows + i]', csv)
        writer = APP.split('private void OnExportData(', 1)[1].split(
            'private void RetireReferenceRead()', 1)[0]
        for name in ('MatExport.Save(', 'ScopeWavExport.Prepare(', 'ScopeExport.WriteCsv(',
                     'ScopeExport.WriteJson('):
            self.assertIn(name, writer)


if __name__ == '__main__':
    unittest.main()
