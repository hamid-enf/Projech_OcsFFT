#!/usr/bin/env python3
"""No-Windows contract guards for the LA's post-stop guide path.

This verifies wiring/ownership/negative controls; it does NOT compile WPF or
prove decoder timings. Run: python -m unittest tools/NativeChartProbe/test_frozen_decoder_guides.py
"""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CHART = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views'


def read(path):
    return path.read_text(encoding='utf-8-sig')


class FrozenDecoderGuides(unittest.TestCase):
    def test_status_wiring_and_stop_path(self):
        xaml = ET.parse(APP / 'LogicAnalyzerWindow.xaml').getroot()
        names = {e.get('{http://schemas.microsoft.com/winfx/2006/xaml}Name') for e in xaml.iter()}
        self.assertIn('FrozenDecoderStatusText', names)
        app = read(APP / 'LogicAnalyzerWindow.xaml.cs')
        logic = read(APP / 'LogicAnalyzerWindow.FrozenGuides.cs')
        self.assertIn('LaneChart.FrozenDecoderClicked += OnFrozenDecoderClicked;', app)
        self.assertIn('InstancePalette[bandTrack % InstancePalette.Length]', app)
        self.assertLess(app.index('BeginFrozenDecoderPass(pass);'), app.index('AddFrozenDecoderEvidence(job,'))
        self.assertLess(app.index('AddFrozenDecoderEvidence(job,'), app.index('FinishFrozenDecoderPass(pass);'))
        self.assertIn('if (pass.LiveSnapshot) return;', logic)
        self.assertIn('if (pass.LiveSnapshot || !_frozenPassAccepted) return;', logic)
        self.assertIn('_decodeRefreshRequested = true;', logic)
        self.assertIn('_deferAutoDecodeOnce = false;\n            PublishCapture(words, words.Length, source', app)
        self.assertIn('ClearFrozenDecoderEvidence();', app)

    def test_instance_owned_evidence_and_honest_budget(self):
        logic = read(APP / 'LogicAnalyzerWindow.FrozenGuides.cs')
        chart = read(CHART / 'NativeLogicAnalyzerChart.FrozenGuides.cs')
        index = read(CHART / 'FrozenDecoderAtlas.cs')
        policy = read(CHART / 'DecoderBandPolicy.cs')
        for token in ('job.BandTrack', 'owner', 'row.Lane',
                      'pass.Plan.CoveredStartSample', 'pass.Plan.CoveredEndSample',
                      '_frozenEvidenceOmitted', 'not shown; zoom alone cannot recover them'):
            self.assertIn(token, logic)
        self.assertIn('item.Lane + 1', index)  # -1 never guessed to be D0
        self.assertIn('index.MaxEnd[mid] < from', index)  # long left-overlapping frames
        self.assertIn('DecoderBandPolicy.CrossesGap(', chart)
        self.assertIn('if (band.IsEventMarker) return true;', policy)
        self.assertIn('NativeEncoderChrome.BadgeHeight', chart)
        self.assertIn('NativeEncoderChrome.GridDashOn', chart)
        self.assertIn('NativeEncoderChrome.PillWidth', chart)
        self.assertIn('NativeEncoderChrome.BannerCornerRadius', chart)
        self.assertIn('row.TransactionStartSeconds.HasValue', logic)  # only verified CS frames
        self.assertIn('band.IsFrameBanner', chart)
        self.assertIn('byOwner.Add(owner, new FrozenOwnerBins', chart)
        self.assertIn('private void DrawFrozenGuideKey(', chart)
        self.assertIn('view.Owners[band.DecoderInstance] = band;', chart)
        self.assertIn('_frozenErrorCounts', logic)  # errors reserve memory ahead of bit guides
        self.assertIn('ClickFrozenDecoder(e.GetPosition(this))', read(CHART / 'NativeLogicAnalyzerChart.cs'))
        self.assertIn('if (_frozenAtlas != null) DrawFrozenDecoderGuides(', read(CHART / 'NativeLogicAnalyzerChart.cs'))

    def test_display_only_capacity_is_not_record_limit(self):
        gate = read(APP / 'LogicAnalyzerWindow.DecodedGate.cs')
        policy = read(ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/DecodedGateRetention.cs')
        self.assertIn('return record && (oldest > start || newest - start > maximum);', policy)
        self.assertIn('return Math.Max(start, Math.Max(oldest, after - maximum));', policy)
        self.assertIn('DecodedGateRetention.RecordLost(_gateRecord', gate)
        self.assertIn('DecodedGateRetention.RecordLost(_gateRecord', gate)
        # Display always uses the bounded retained tail; a Record is sliced
        # separately from Start..End, never from that display tail.
        self.assertIn('int maximum = _liveFreezeLimitSamples;', gate)
        self.assertIn('selected = _liveRecord.SliceAbsolute(_gate.StartSample, selectedAfter,', gate)
        self.assertIn('SaveGateInterval(_gateFile, selected, selectedSeams,', gate)
        self.assertNotIn('The first decoded interval exceeded retained capacity or the 50,000,000-word .enfla limit.', gate)

    def test_decoded_filter_opens_once_and_ignores_only_published_values(self):
        core = read(ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/DecodedValueIgnoreFilter.cs')
        app = read(APP / 'LogicAnalyzerWindow.xaml.cs')
        gate = read(APP / 'LogicAnalyzerWindow.DecodedGate.cs')
        xaml = read(APP / 'LogicAnalyzerWindow.xaml')
        self.assertIn('GateIgnoreBox', xaml)
        self.assertIn('DecodedValueIgnoreFilter.Parse(GateIgnoreBox.Text)', gate)
        self.assertIn('DecodedValueIgnoreFilter.Parse(GateIgnoreBox.Text)', app)
        self.assertIn('_gate.Started && !_gate.RequiresEnd', gate)
        self.assertIn('foreach (DecoderInstanceCfg inst in _instances)', app)
        self.assertIn('inst.LastResult = null;', app)
        self.assertIn('inst.LastResultCapture = null;', app)
        self.assertIn('if (_liveDirty && (_gateStart == null || (_gate != null && _gate.Started)', app)
        self.assertIn('|| !_displayIgnore.IsEmpty))', app)
        self.assertIn('if (result != null && !_displayIgnore.IsEmpty)', app)
        self.assertLess(app.index('_displayIgnore.Apply(result)'), app.index('inst.LastResult = result;'))
        self.assertIn('long firstWindowSample = absoluteBase + heldCount - wordCount;', app)
        self.assertIn('liveTimeOffset = Math.Max(0.0, firstWindowSample)', app)
        self.assertIn('DecodedGateCondition.TryReadNumber', core)
        self.assertIn('result.Annotations.RemoveAll', core)
        self.assertIn('result.BitAnnotations.RemoveAll', core)
        self.assertNotIn('_displayIgnore.Apply', gate)  # original stream owns Start/End

    def test_frozen_chrome_tracks_encoder_geometry_without_inventing_intervals(self):
        chart = read(CHART / 'NativeLogicAnalyzerChart.FrozenGuides.cs')
        encoder = read(ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs')
        for geometry in ('BannerTop', 'BannerHeight', 'BadgeTop', 'BadgeHeight',
                         'BoundaryTop', 'GridTop', 'PillAnchor', 'PillTop',
                         'PillFits', 'BadgeFits', 'CentredTextLeft'):
            self.assertIn('NativeEncoderChrome.' + geometry, chart)
            self.assertIn('NativeEncoderChrome.' + geometry, encoder)
        for contract in ('FrozenZeroFill', 'FrozenOneFill', 'FrozenTint(band.Color, false)',
                         'FrozenGuideTypeface', 'trackHeight >= 58',
                         'dc.PushClip(new RectangleGeometry(new Rect(plot.Left, top, plot.Width, h)))',
                         'band.StartSeconds >= _from', 'band.EndSeconds <= _to',
                         'DecoderBandPolicy.ShowBitGrid', 'DecoderBandPolicy.ShowBitValue',
                         'cells.Coverage[first]++', 'cells.Coverage[after]--',
                         'active += cells.Coverage[b]', 'Math.Min(100000, plot.Width * rows.Length * 4)'):
            self.assertIn(contract, chart)
        self.assertNotIn('badgeHeight < 8', chart)  # no scaled-down fake encoder banner

    def test_display_gate_does_not_confuse_visual_caps_with_lost_rows_or_record_mode(self):
        core = read(ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/DecodedGateCoverage.cs')
        gate = read(APP / 'LogicAnalyzerWindow.DecodedGate.cs')
        self.assertIn('DecodedGateCoverage.FirstBlockingWarning(result.Warnings)', gate)
        self.assertNotIn('w.IndexOf("row", StringComparison.OrdinalIgnoreCase)', gate)
        self.assertIn('string recordNote = _gateRecord ?', gate)
        self.assertIn('LostRows.IsMatch(warning)', core)
        self.assertIn('word', core)

    def test_error_is_not_a_fabricated_error_frame(self):
        logic = read(APP / 'LogicAnalyzerWindow.FrozenGuides.cs')
        self.assertIn('row.StartSeconds, row.StartSeconds,', logic)
        self.assertIn('error ? a.StartSeconds : a.EndSeconds', logic)
        self.assertIn('if (a.Lane < 0 || a.Lane >= capture.LaneCount) continue;', logic)
        self.assertIn('lane >= 0 && _visibleRows[i].Lane >= 0', logic)  # guard against wrong-lane table selection
        self.assertIn('!ownedRows.Contains(_visibleRows[i])', logic)
        self.assertIn('SelectDecoderPage(instance, false)', logic)


if __name__ == '__main__':
    unittest.main()
