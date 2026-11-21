"""Guard the UI-owned export gate and its worker-wide release.

The companion CoreCLR probe exercises the real handler against an actual
filesystem path with fake dialog/dispatcher and a controlled writer.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class ExportInFlight(unittest.TestCase):
    def test_one_worker_owns_export_from_dialog_until_disposal(self):
        export = APP.split('private void OnExportData(', 1)[1].split(
            'private void RetireReferenceRead()', 1)[0]
        self.assertLess(export.index('if (_exportInFlight)'), export.index('CollectExportChannels('))
        self.assertLess(export.index('if (_exportInFlight)'), export.index('dialog.ShowDialog(this)'))
        self.assertLess(export.index('_exportInFlight = true;'), export.index('System.Threading.Tasks.Task.Run(delegate'))
        worker = export.split('System.Threading.Tasks.Task.Run(delegate', 1)[1]
        self.assertLess(worker.index('try\n                {'), worker.index('if (mat)'))
        self.assertLess(worker.index('if (mat)'), worker.index('if (wavSelected)'))
        self.assertLess(worker.index('if (wavSelected)'), worker.index('ScopeExport.RowCount(snapshot)'))
        self.assertLess(worker.index('new System.IO.StreamWriter('), worker.index('finally\n                {'))
        release = worker.split('finally\n                {', 1)[1]
        self.assertIn('Dispatcher.BeginInvoke(new Action(delegate { _exportInFlight = false; }));', release)
        self.assertNotIn('generation != _exportGeneration', release)


if __name__ == '__main__':
    unittest.main()
