"""Source-wiring guards for v14 UI changes (not a WPF/board execution test)."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CHART = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs'
TRANSPORT = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs'


def text(path):
    return path.read_text(encoding='utf-8-sig')


class V14ClosureWiring(unittest.TestCase):
    def test_finite_gate_yields_to_dispatcher_and_supports_cancel(self):
        gate = text(APP / 'LogicAnalyzerWindow.DecodedGate.cs')
        ui = text(APP / 'LogicAnalyzerWindow.xaml.cs')
        self.assertIn('private async Task<bool> TryPublishFiniteGate', gate)
        self.assertIn('GateScanBatch batch = await Task.Run(', gate)
        self.assertIn('cancellation.Token.ThrowIfCancellationRequested();', gate)
        self.assertIn('if (_finiteGateScanBusy)', ui)
        self.assertIn('if (_finiteGateScanCancellation != null) _finiteGateScanCancellation.Cancel();', ui)
        self.assertIn('await TryPublishFiniteGate(', ui)

    def test_failed_live_join_and_stop_never_imply_success(self):
        ui = text(APP / 'LogicAnalyzerWindow.xaml.cs')
        transport = text(TRANSPORT)
        self.assertIn('if (!workerExited)', ui)
        self.assertIn('snapshotGaps = _liveRecord.SegmentGapsFor(words.Length);', ui)
        self.assertIn('!ConfirmPreviousLogicStop(board)', ui)
        self.assertIn('_logicStopUnconfirmed = true;', ui)
        self.assertIn('workerEx is Enf.OcsFFT.Transport.EnfDevice.LogicStopUnconfirmedException', ui)
        self.assertIn('if (_liveWorker == null && !_logicStopUnconfirmed && !_boardCaptureBusy', ui)
        self.assertIn('public sealed class LogicStopUnconfirmedException', transport)
        self.assertIn('StopLogic();\n            }\n\n            if (abort != null && abort()) return null;', transport)

    def test_frozen_click_and_live_guides_have_bounded_work(self):
        ui = text(APP / 'LogicAnalyzerWindow.xaml.cs')
        guides = text(APP / 'LogicAnalyzerWindow.FrozenGuides.cs')
        chart = text(CHART)
        self.assertIn('BitGuideCoverage.Find(decoder.Name)', ui)
        self.assertIn('SelectDecoderPage(instance, false)', guides)
        self.assertIn('new HashSet<DecoderRow>', guides)
        self.assertIn('text.Trimming = TextTrimming.CharacterEllipsis;', chart)
        self.assertIn('dc.PushClip(new RectangleGeometry', chart)
        self.assertIn('band.StartSeconds >= _from', chart)
        self.assertIn('row.StartSeconds.ToString("F9"', ui)
        self.assertIn('!object.ReferenceEquals(inst.LastResultCapture, _capture)', ui)
        self.assertIn('!SameDecodeOptions(cfg.Config, cfg.LastResultConfig)', ui)
        self.assertIn('!object.ReferenceEquals(cfg.LastResultDecoder, decoder)', ui)
        self.assertNotIn('ProtocolTrigger.First(_capture, decoder, cfg.Config, filter)', ui)


if __name__ == '__main__':
    unittest.main()
