#!/usr/bin/env python3
"""Check LA native feature and both SDK probe project links, without WPF.

The Linux runners use explicit source lists; the SDK project files are a
separate build path and must include the same new product adapter/handler.
"""
from pathlib import Path
import re
import sys
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PURE = ROOT / 'tools/NativeChartProbe/NativeChartProbe.csproj'
STUB = ROOT / 'tools/NativeChartWpfStubProbe/NativeChartWpfStubProbe.csproj'
XAML = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml'


def includes(xml):
    return {node.get('Include', '').replace('\\', '/') for node in ET.fromstring(xml).iter('Compile')}


def missing(pure, stub):
    a, b = includes(pure), includes(stub)
    needed = {
        'pure native LA slice': '../../OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeLogicSlice.cs' in a,
        'fake native sources': '../../OcsFFT_Solution/src/OcsFFT.Charting.Native/*.cs' in b,
        'fake product LA handler': '../../OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.NativePreview.cs' in b,
    }
    return [name for name, ok in needed.items() if not ok]


class LogicIntegration(unittest.TestCase):
    def test_sdk_project_links_and_negative_controls(self):
        pure, stub = PURE.read_text(), STUB.read_text()
        self.assertEqual([], missing(pure, stub))
        for path in ('../../OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeLogicSlice.cs',
                     '../../OcsFFT_Solution/src/OcsFFT.Charting.Native/*.cs',
                     '../../OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.NativePreview.cs'):
            self.assertTrue(missing(pure.replace(path, 'missing.cs'), stub.replace(path, 'missing.cs')))

    def test_actual_button_handler_and_live_warning(self):
        xaml = ET.parse(XAML).getroot(); x = '{http://schemas.microsoft.com/winfx/2006/xaml}'
        button = next((e for e in xaml.iter() if e.get(x + 'Name') == 'NativeLogicPreviewButton'), None)
        self.assertIsNotNone(button)
        self.assertEqual('OnOpenNativeLogicPreview', button.get('Click'))
        self.assertEqual('Native snapshot', button.get('Content'))
        self.assertIn('Stop Live', button.get('ToolTip', ''))
        self.assertIn('8192', button.get('ToolTip', ''))

    def test_board_route_is_explicit_and_page_does_not_repeat_warnings(self):
        xaml = ET.parse(XAML).getroot(); x = '{http://schemas.microsoft.com/winfx/2006/xaml}'
        self.assertFalse(any(e.get(x + 'Name') == 'BoardSpiCaptureButton' for e in xaml.iter()))
        self.assertFalse(any(e.get('Click') == 'OnOpenBoardDecodedOnly' for e in xaml.iter()))
        source = next(e for e in xaml.iter() if e.get(x + 'Name') == 'DecodeSourceCombo')
        labels = [e.get('Content', '') for e in source]
        self.assertIn('Board · unavailable (all decoders)', labels)
        self.assertNotIn('Board SPI · separate', labels)
        self.assertIn('Rebuilt clock · not implemented', labels)
        code = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        summary = code.split('private void RefreshPageSummary()', 1)[1].split('private void MapDemoPin(', 1)[0]
        self.assertNotIn('string.Join(" \\u00b7 ", res.Warnings)', summary)
        self.assertIn('res.Warnings.Count', summary)
        self.assertIn('DecodeRouteNote.ToolTip = detail;', code)
        col = next(e for e in xaml.iter() if e.get(x + 'Name') == 'DecodeColumn')
        self.assertEqual('360', col.get('Width'))
        self.assertIn('private double _decodeDockWidth = 360.0;', code)

    def test_live_projection_cannot_be_invalidated_every_tick(self):
        code = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        native = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs').read_text()
        tick = code.split('private void OnLiveTick(', 1)[1].split('private void RefreshLiveQualitySnapshot(', 1)[0]
        self.assertIn('if (LaneChart.IsLongProjectionInFlight) return;', tick)
        self.assertLess(tick.index('ScheduleLiveAutoDecode();'), tick.index('if (LaneChart.IsLongProjectionInFlight) return;'))
        self.assertLess(tick.index('if (LaneChart.IsLongProjectionInFlight) return;'), tick.index('_liveDirty = false;\n            long count = 0;'))
        self.assertIn('public bool IsLongProjectionInFlight { get { return _projecting; } }', native)
        self.assertIn('if (generation != _generation)', native)  # never publish a stale frame
        self.assertIn('if (_liveRunning && !_liveFollow)', code)
        self.assertIn('state += " [view paused; End resumes]";', code)
        self.assertNotIn('decode is NOT capped', code)

    def test_live_chart_uses_atomic_multiburst_snapshot_without_fabricated_edges(self):
        code = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        tick = code.split('private void OnLiveTick(', 1)[1].split('private void RefreshLiveQualitySnapshot(', 1)[0]
        record = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveRecord.cs').read_text()
        self.assertIn('CopyTailWithSegments(liveBuffer,', tick)
        self.assertIn('snapshotEnd = _liveRecord.NewestAbsoluteSampleExclusive;', tick)
        self.assertLess(tick.index('CopyTailWithSegments(liveBuffer,'),
                        tick.index('snapshotEnd = _liveRecord.NewestAbsoluteSampleExclusive;'))
        self.assertIn('double t0 = (snapshotEnd - tail.Length) / rate;', tick)
        self.assertIn('double end = snapshotEnd / rate;', tick)
        self.assertIn('LogicFilter.Apply(tail, ChannelCatalog.DigitalInputCount,\n                    _laneMinSamples, 0, 0, liveSeams,', tick)
        self.assertIn('UpdateLaneEdgeCounts(tail, 0, 0, liveSeams,', tick)
        self.assertIn('var holdCap = new LogicCapture(tail, rate, ChannelCatalog.DigitalInputCount)\n                    { SegmentStarts = liveSeams };', tick)
        self.assertIn('var alignCap = new LogicCapture(tail, rate, ChannelCatalog.DigitalInputCount)\n                    { SegmentStarts = liveSeams };', tick)
        self.assertLess(tick.index('LaneChart.SetCaptureSegments(0, 0, liveSeams);'),
                        tick.index('LaneChart.ShowCapture(tail, rate, t0);'))
        self.assertNotIn('PlanLatestContiguous(wantedTail)', tick)
        self.assertIn('segmentStarts = ProjectBurstStarts(_dropped + (_count - written), written);', record)
        self.assertIn('if (destination.Length < want)', record)

    def test_pin_map_role_and_selector_stay_in_one_resizable_card(self):
        xaml = ET.parse(XAML).getroot()
        x = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
        panel = next(e for e in xaml.iter() if e.get(x) == 'PinMapPanel')
        self.assertTrue(panel.tag.endswith('UniformGrid'))
        self.assertEqual('2', panel.get('Columns'))
        code = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        editor = code.split('private void RebuildPinMap()', 1)[1].split('private void UpdateDecodeHint()', 1)[0]
        self.assertIn('PinMapPanel.Columns = pins == null || pins.Length < 2 ? 1 : 2;', editor)
        self.assertIn('Child = new StackPanel', editor)
        self.assertIn('PinMapPanel.Children.Add(card);', editor)
        self.assertNotIn('PinMapPanel.Children.Add(combo);', editor)
        self.assertIn('_pinMapCombos[role] = combo;', editor)  # existing edit/save behavior
        self.assertIn('combo.SelectionChanged += delegate', editor)

    def test_48_rate_ceiling_and_deep_host_depths_are_distinct_from_board_dma(self):
        root = ET.parse(XAML).getroot()
        x = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
        laws = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs').read_text()
        app = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        fw = (ROOT / 'firmware/enf/enf.h').read_text()
        self.assertIn('MaxPerfRateHz = 48000000;', laws)
        self.assertIn('ENF_LOGIC_MAXPERF_RATE  48000000u', fw)
        self.assertIn('PortHByteSamples = 65504;', laws)
        self.assertIn('HostFreezeMaximumSamples = 50000000;', laws)
        self.assertIn('return Math.Max(chosenBytes, (long)selectedDepth * sizeof(uint));', laws)
        self.assertIn('_liveRecord = new LiveRecord(SelectedLiveBudgetBytes());', app)
        self.assertIn('long FreezeMax = _liveFreezeLimitSamples;', app)
        self.assertIn('Math.Min(depth, LogicLaws.BoardDepthCeiling(groups, caps))', app)
        self.assertIn('CaptureTriggeredRecord(', app)
        self.assertIn('CaptureDeepStreamRecord(rate, depth, groups, laneMask', app)
        transport = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs').read_text()
        stream = transport.split('public EnfLogicCapture CaptureDeepStreamRecord(', 1)[1].split('public EnfLogicCapture CaptureTriggeredRecord(', 1)[0]
        self.assertLess(stream.index('new ushort[depth]'),
                        stream.index('TryArmLogicStream(out refusal, out pushActive)'),
                        'deep host buffer must be allocated before the board is armed')
        for token in ('TryArmLogicStream(out refusal, out pushActive)',
                      'new ushort[depth]', 'if (dropped != 0)',
                      'stream rate changed mid-record', 'StopLogic();',
                      'Incomplete record discarded.', 'DepthMax = boardDepth',
                      'HostAssembled = true'):
            self.assertIn(token, stream)
        triggered = transport.split('public EnfLogicCapture CaptureTriggeredRecord(', 1)[1].split('public EnfLogicCapture ConfigureLogicLive(', 1)[0]
        self.assertLess(triggered.index('var collector = new LogicTriggeredCollector('),
                        triggered.index('TryArmLogicStream(out armRefusal, out pushActive)'),
                        'high-rate trigger buffers must be reserved before ARM')
        self.assertIn('!HostAssembled && DepthMax > 0 && RequestedDepth > DepthMax', transport)
        self.assertIn('captured.HostAssembled', app)
        self.assertIn('expandedWords = new uint[raw.Length]', app)
        self.assertIn('LiveDecodeSpanForRate(RequestedLiveDecodeSpanSamples(), _liveRate)', app)
        depth = next(e for e in root.iter() if e.get(x) == 'DepthCombo')
        values = [e.get('Content') for e in depth if e.tag.endswith('ComboBoxItem')]
        self.assertEqual(len(values), 8)
        self.assertEqual(values[-3:], ['10,000,000 (host Live/trigger)',
                                       '20,000,000 (host Live/trigger)',
                                       '50,000,000 (host Live/trigger)'])
        self.assertIn('Even 100,000 exceeds', depth.get('ToolTip', ''))
        self.assertIn('bool deepStreamCapture = !useArmedTrigger && depth > effDepthHint;', app)
        for name in ('QuickRateCombo', 'RateCombo'):
            combo = next(e for e in root.iter() if e.get(x) == name)
            self.assertNotIn('60 MS/s (Experimental Max Perf)',
                             [e.get('Content') for e in combo])
        self.assertNotIn('1 MS/s cannot resolve a fast bus', app)

    def test_retired_raw_event_trigger_has_no_la_entry_point(self):
        root = ET.parse(XAML).getroot()
        names = {e.get('{http://schemas.microsoft.com/winfx/2006/xaml}Name') for e in root.iter()}
        self.assertFalse({'RawEventCheck', 'RawStartBox', 'RawEndBox'} & names)
        app = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        gate = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.DecodedGate.cs').read_text()
        for token in ('CaptureRawEventRecord', 'RawEventCheck', 'RawStartBox', 'RawEndBox'):
            self.assertNotIn(token, app)
            self.assertNotIn(token, gate)

    def test_primary_la_chart_uses_native_projection_not_scichart(self):
        code = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        native = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs').read_text()
        self.assertIn('private readonly NativeLogicAnalyzerChart LaneChart;', code)
        self.assertIn('LaneChart = new NativeLogicAnalyzerChart();', code)
        self.assertNotIn('LaneChart = new DigitalLaneChart();', code)
        self.assertIn('NativeLogicSlice.FromVisibleWords(', native)
        self.assertIn('NativeLogicSlice.TryFromVisibleWordsEdgePreserving(', native)
        self.assertIn('NativeLogicDensityProjection.Build(', native)
        self.assertIn('Task.Run(() =>', native)
        self.assertIn('if (generation != _generation)', native)
        self.assertIn('if (trace.BreakBefore(j))', native)
        self.assertIn('_t0 + bin.First / _rate', native)
        self.assertIn('RaiseView(true)', native)
        self.assertIn('RaiseView(false)', native)
        self.assertIn('uint mask = _visible[_snapLane] ? 1u << _snapLane : 0u;', native)
        self.assertIn('LaneChart.SelectedSnapLane = LaneCombo.SelectedIndex;', code)
        self.assertIn('DecoderBandDensityProjection.Build(', native)
        self.assertNotIn('SciChart', native.split('using System;', 1)[-1])
        self.assertIn('public sealed partial class NativeLogicAnalyzerChart : FrameworkElement, IZoomableChart, IVerticalPanChart', native)
        # Every LA call site must bind to the new control, rather than
        # quietly dropping a method/event behind an empty compatibility shim.
        sources = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views').glob('LogicAnalyzerWindow*.cs')
        used = set().union(*(set(re.findall(r'\bLaneChart\.([A-Za-z_]\w*)', p.read_text(encoding='utf-8-sig')))
                             for p in sources))
        self.assertGreaterEqual(len(used), 35)
        native_parts = native + (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.FrozenGuides.cs').read_text()
        missing = sorted(name for name in used if not re.search(
            r'public\s+[^;\n]+\b' + name + r'\b', native_parts))
        self.assertEqual([], missing)

    def test_dense_decode_overlay_counts_errors_instead_of_uniformly_sampling(self):
        xaml = ET.parse(XAML).getroot(); x = '{http://schemas.microsoft.com/winfx/2006/xaml}'
        self.assertTrue(any(e.get(x + 'Name') == 'DecodeChartDensityText' for e in xaml.iter()))
        code = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        chart = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs').read_text(encoding='utf-8-sig')
        self.assertIn('LaneChart.BandViewRendered += delegate { UpdateChartDensityStatus(); };', code)
        self.assertFalse((ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/BoardDecodedOnlyWindow.cs').exists())
        self.assertFalse((ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.BoardDecode.cs').exists())
        self.assertIn('if (beforeLimit > BandBoxBudget)', chart)
        self.assertLess(chart.index('RenderBandDensity(gaps);'), chart.index('DecoderBandPolicy.Limit(lod, BandBoxBudget)'))
        self.assertIn('density.ErrorStarts', chart)
        self.assertIn('error starts (red)', code)

    def test_lane_zoom_decoder_priority_and_editor_report(self):
        native = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs').read_text()
        xaml = ET.parse(XAML).getroot(); x = '{http://schemas.microsoft.com/winfx/2006/xaml}'
        decoder = next(e for e in xaml.iter() if e.get(x + 'Name') == 'DecodeList')
        columns = next(e for e in decoder.iter() if e.tag.endswith('GridView'))
        headings = [e.get('Header') for e in columns]
        self.assertEqual(['decoder · source', 'kind', 'decoded value / detail',
                          'start (s)', 'dur (s)'], headings)
        self.assertIn('Color[] LaneColors', native)
        self.assertIn('LanePens[lane]', native)
        self.assertIn('LaneHigh[lane]', native)
        self.assertIn('LaneLow[lane]', native)
        self.assertIn('_originalFrom-delta,_originalTo-delta', native)
        self.assertIn('Math.Exp(Math.Max(-400, Math.Min(400, motion)) / 180.0)', native)
        self.assertIn('Math.Abs(dx) >= Math.Abs(dy) ? dx : dy', native)
        self.assertIn('SetViewWindow(from, from+span, false);\n                    RaiseView(false);', native)
        self.assertIn('double margin = extent * .25;', native)
        self.assertIn('SetLiveAvailableSpan(', native)
        self.assertIn('private static readonly Brush RailAlternate', native)

    def test_native_levels_and_hover_are_source_only_and_seam_bounded(self):
        native = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs').read_text()
        self.assertIn('private void DrawSampleLevelLabels(', native)
        self.assertIn('DrawSampleLevelLabels(dc, lane, y, h, plot);', native)
        self.assertIn('DrawHoverRun(dc, rows, h, plot);', native)
        self.assertIn('DrawHoverReadout(dc);', native)
        self.assertIn('private void DrawHoverReadout(DrawingContext dc)', native)
        self.assertIn('if (_hoverReadout != detail || _hoverPairComplete != pairComplete)', native)
        self.assertIn('else UpdateHoverReadout(_hoverLane, hoverSample);', native)
        self.assertIn('if (IsIgnoredAt(_hoverLane, _t0 + hoverSample / _rate))', native)
        self.assertIn('&& !IgnoredIntersects(_hoverLane, run.Start, run.End)', native)
        self.assertIn('if (IsIgnoredAt(lane, _t0 + index / _rate))', native)
        self.assertIn('&& !IgnoredIntersects(lane, run.Start, run.NextEnd)', native)
        self.assertIn('|| IgnoredIntersects(lane, cursor, lowEnd)', native)
        self.assertIn('&& !IgnoredIntersects(lane, start, lastKnown)', native)
        self.assertIn('UpdateHoverReadout(lane, index);', native)
        self.assertIn('if (ToolTip != null) ToolTip = null;', native)
        self.assertIn('Pair arrows below: schematic, not time-scaled.', native)
        self.assertIn('double arrowHeight = _hoverPairComplete && width >= 210 ? 26 : 0;', native)
        self.assertIn('if (run.EndIsEdge && run.NextEndIsEdge && run.NextEnd > run.End)', native)
        self.assertIn('F("0", 10, LaneBrushes[lane])', native)
        self.assertIn('F("1", 10, LaneBrushes[lane])', native)
        self.assertIn('FormattedText zero = _cachedZeroTexts[lane];', native)
        self.assertIn('FormattedText one = _cachedOneTexts[lane];', native)
        self.assertIn('FormattedText text = level == 0 ? zero : one;', native)
        self.assertIn('_dragKind != 0 || _words == null || h < 24', native)
        self.assertNotIn('_exact != null && _after - _first <= MaxLevelLabelSamples\n                        && TryLevelRun', native)
        self.assertIn('_after - _first > MaxLevelLabelSamples', native)
        self.assertIn('!IsSeam(end)', native)
        self.assertIn('SegmentBounds(index, out segStart, out segEnd)', native)
        self.assertIn('start > segStart && (_words[start - 1] & mask) != level', native)
        self.assertIn('end < segEnd && (_words[end] & mask) != level', native)
        self.assertIn('MaxHoverRunWalk = 65536', native)
        self.assertIn('MaxAverageCycles = 64', native)
        self.assertIn('if (b - a < 3) return;', native)
        self.assertIn('TryAverageCycles(lane, run, out cycles, out highSum, out lowSum)', native)
        self.assertIn('Duration((run.End - run.Start) / _rate)', native)
        self.assertIn('mean sampled duty', native)
        self.assertIn('Frequency(1 / period)', native)
        self.assertIn('if (run.StartIsEdge && run.EndIsEdge\n                && !IgnoredIntersects(_hoverLane, run.Start, run.End))', native)
        self.assertIn('sampled duty', native)
        self.assertIn('not analog pulse duty or proof of every clock edge', native)
        self.assertIn('No retained source sample at this time', native)
        # The reported 41/83/167 ns at 24 MS/s and 50/100 ns at 20 MS/s
        # match 1/2/4 source-sample intervals. These numbers cannot by
        # themselves distinguish a skipped edge from a physical clock stall.
        for rate_hz, samples, width_ns in ((24_000_000, 1, 41.667),
                                           (24_000_000, 2, 83.333),
                                           (24_000_000, 4, 166.667),
                                           (20_000_000, 1, 50.0),
                                           (20_000_000, 2, 100.0)):
            self.assertAlmostEqual(samples * 1e9 / rate_hz, width_ns, delta=.001)
        # A 20 MS/s sampler need not observe every half-cycle of an 11.5 MHz
        # square clock even with ideal 50% duty and no network losses.
        rate, cycles = 20_000_000, 19
        for clock in (11_500_000, 12_000_000):
            sampled = [int((i / rate * clock) % 1 < .5)
                       for i in range(int(cycles * rate / clock) + 2)]
            observed = sum(a != b for a, b in zip(sampled, sampled[1:]))
            self.assertLess(observed, 2 * cycles)
            self.assertLess(rate / clock, 2.0)

    def test_live_zoom_follow_and_decode_pass_atomicity(self):
        code = Path(str(XAML) + '.cs').read_text(encoding='utf-8-sig')
        start = code.index('private string RunDecodersCore()')
        finish = code.index('private void ApplyDecodePass(DecodePass pass)')
        launcher = code[start:finish]
        self.assertNotIn('DecodeList.Items.Clear();', launcher)
        self.assertNotIn('_decodeRows.Clear();', launcher)
        self.assertIn('if (_decodeInFlight)', launcher)
        self.assertIn('pass.SessionVersion != _decodeSessionVersion', launcher)
        self.assertIn('SnapshotDecoderConfig(inst.Config)', launcher)
        apply = code[finish:code.index('private void UpdateChartDensityStatus()', finish)]
        self.assertLess(apply.index('_decodeRows.Clear();'), apply.index('foreach (DecodePassJob job'))
        self.assertIn('ElapsedMilliseconds - pass.StartedMs', apply)
        self.assertIn('LaneChart.SetLiveAvailableSpan(Math.Min(visibleCount, LiveChartMaxTailSamples) / rate);', code)
        self.assertIn('long visibleCount = count;', code)  # raw pre-Start samples remain navigable
        self.assertIn('SetDecodedGateOverlay(_displayGateFromSeconds',
                      (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.DecodedGate.cs').read_text())
        self.assertIn('only ONE worker', code)
        self.assertIn('Array.BinarySearch(absoluteSeams', code)
        self.assertIn('long[] decodeSeams = DeepDecodePlanner.Widen(absoluteSeams);', code)
        self.assertIn('sliceBuffers, pass.AbsoluteSeams)', code)
        # Seam slicing excludes the first sample (no cross-window edge),
        # includes every seam inside the window, excludes its far boundary.
        import bisect
        seams = [1, 42, 65536, 1048575, 1048576, 1500000, 1999999]
        for start, end in [(0, 65536), (42, 1048576), (1048576, 2000000)]:
            first = bisect.bisect_left(seams, start + 1)
            local = [v - start for v in seams[first:] if v < end]
            self.assertEqual([v - start for v in seams if start < v < end], local)
        self.assertIn('RaiseView(false); // zoom must NEVER turn off Live follow',
                      (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs').read_text())

    def test_miso_only_board_spi_is_primary_data_not_fabricated_mosi(self):
        plan = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/BoardSpiDecodePlan.cs').read_text()
        core_tests = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs').read_text(encoding='utf-8-sig')
        self.assertIn('(!mosi.HasValue && !miso.HasValue)', plan)
        self.assertIn('primaryIsMiso = !mosi.HasValue;', plan)
        self.assertIn('DataLane = data, MisoLane = primaryIsMiso ? -1 : (miso ?? -1)', plan)
        self.assertIn('primaryIsMiso && wireKind == HwFrameKind.Mosi', plan)
        self.assertFalse((ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/BoardDecodedOnlyWindow.cs').exists())
        self.assertFalse((ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.BoardDecode.cs').exists())
        self.assertIn('LA board SPI three-wire MISO-only uses actual D1 data', core_tests)
        self.assertIn('LA board SPI SCLK plus MOSI works without optional CS', core_tests)

    def test_compact_lane_padding_preserves_data_coordinates(self):
        chart = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs').read_text(encoding='utf-8-sig')
        self.assertIn('CompactHiddenLanes ? LaneStep * 0.75 : 0.0', chart)
        self.assertIn('new DoubleRange(-LaneViewPadding, span + LaneViewPadding)', chart)
        self.assertIn('ApplyLaneRange(-LaneViewPadding, span + LaneViewPadding)', chart)
        self.assertEqual(2, chart.count('Math.Min(LaneViewSpan, ySpan * yFactor)'))
        self.assertIn('if (_decoderGuideCanvas != null) _decoderGuideCanvas.Children.Clear();',
                      chart.split('private void ScheduleBandLod()', 1)[1].split('private void RenderBandsForViewport()', 1)[0])
        # The padding is a viewport margin only, not a changed time or
        # per-lane level coordinate. Three 8-unit lanes: [-6, 30] fit.
        field, pad = 3 * 8, 8 * .75
        self.assertEqual((-6, 30), (-pad, field + pad))
        self.assertIn('double baseY = LaneBaseY(band.Lane);', chart)
        self.assertIn('X1 = band.StartSeconds', chart)

    def test_actual_codebehind_delegates_and_guards_catch_a_missing_handler(self):
        # The WPF partial is valid, but two existing lexical XAML guards
        # inspect only the paired .xaml.cs file. Keep the public wiring there
        # rather than weakening either guard. Exercise both against a mutant.
        sys.path.insert(0, str(ROOT))
        from tools import static_checks as checks
        behind = Path(str(XAML) + '.cs').resolve()
        code = behind.read_text(encoding='utf-8-sig')
        self.assertRegex(code, re.compile(
            r'void\s+OnOpenNativeLogicPreview\s*\(\s*object\s+sender\s*,\s*RoutedEventArgs\s+e\s*\)'
            r'\s*\{\s*OnNativeLogicPreview\s*\(\s*sender\s*,\s*e\s*\)\s*;\s*\}'))
        original = checks.read_text
        def broken(path):
            data = original(path)
            if Path(path).resolve() == behind:
                self.assertEqual(1, data.count(b'void OnOpenNativeLogicPreview('))
                data = data.replace(b'void OnOpenNativeLogicPreview(', b'void MissingNativeHandler(', 1)
            return data
        for guard in (checks.check_handlers, checks.check_xaml_handlers_resolve):
            # This probe is scoped to LA. The repository-wide lexical guard
            # also reports unrelated partial-file handlers in DspLab, etc.;
            # treating those pre-existing diagnostics as LA failures hid the
            # one regression this test is meant to catch.
            def la_issues():
                return [item for item in guard() if 'LogicAnalyzerWindow.xaml' in item]
            self.assertEqual([], la_issues(), guard.__name__)
            with patch.object(checks, 'read_text', side_effect=broken):
                self.assertTrue(any('OnOpenNativeLogicPreview' in x for x in la_issues()))


if __name__ == '__main__':
    unittest.main(verbosity=2)
