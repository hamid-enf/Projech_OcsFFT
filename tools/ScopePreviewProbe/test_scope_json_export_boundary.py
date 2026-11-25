"""Source checks that strict JSON validation precedes opening the export file.

The method probe and Core self-test exercise actual writer behavior separately.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
CORE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeExport.cs').read_text(encoding='utf-8-sig')


class JsonExportBoundary(unittest.TestCase):
    def test_worker_refuses_before_destination_stream_opens(self):
        export = APP.split('private void OnExportData(', 1)[1].split(
            'private void RetireReferenceRead()', 1)[0]
        worker = export.split('System.Threading.Tasks.Task.Run(delegate', 1)[1]
        self.assertLess(worker.index('if (json) ScopeExport.RequireFiniteJsonNumbers(snapshot, origin);'),
                        worker.index('new System.IO.StreamWriter('))
        self.assertLess(worker.index('new System.IO.StreamWriter('),
                        worker.index('ScopeExport.WriteJson('))
        self.assertIn('ScopeExport.WriteCsv(', worker)

    def test_core_rejects_exported_tail_before_json_head(self):
        writer = CORE.split('public static void WriteJson(', 1)[1].split(
            'public static void RequireFiniteJsonNumbers(', 1)[0]
        self.assertLess(writer.index('RequireFiniteJsonNumbers(channels, t0Seconds);'),
                        writer.index("writer.Write('{');"))
        guard = CORE.split('public static void RequireFiniteJsonNumbers(', 1)[1].split(
            'public static int RowCount(', 1)[0]
        self.assertIn('for (int i = channels[c].Length - rows;', guard)
        self.assertIn('double.IsNaN(sample) || double.IsInfinity(sample)', guard)
        self.assertIn('double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds)', guard)
        csv = CORE.split('public static void WriteCsv(', 1)[1].split(
            'public static string ToJson(', 1)[0]
        self.assertNotIn('RequireFiniteJsonNumbers(', csv)


if __name__ == '__main__':
    unittest.main()
