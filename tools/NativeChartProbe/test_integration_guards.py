#!/usr/bin/env python3
"""Mutate scratch text overlays and require the lab integration guards to reject them."""
import importlib.util
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('native_contract', Path(__file__).with_name('check_integration.py'))
contract = importlib.util.module_from_spec(spec)
spec.loader.exec_module(contract)

BASE = 'OcsFFT_Solution/'
APP = BASE + 'src/OcsFFT.App/'
WB = BASE + 'src/OcsFFT.Core/Workbench.cs'
NATIVE = BASE + 'src/OcsFFT.Charting.Native/'
CASES = [
    (APP + 'OcsFFT.App.csproj', '<ProjectReference Include="..\\OcsFFT.Charting.Native\\OcsFFT.Charting.Native.csproj" />', '', 'native lab project'),
    (APP + 'OcsFFT.App.csproj', '<ProjectReference Include="..\\OcsFFT.Charting\\OcsFFT.Charting.csproj" />', '', 'SciChart project reference'),
    (NATIVE + 'OcsFFT.Charting.Native.csproj', '</Project>', '<ItemGroup><Reference Include="SciChart.Core" /></ItemGroup></Project>', 'external chart packages'),
    (BASE + 'OcsFFT.sln', 'src\\OcsFFT.Charting.Native\\OcsFFT.Charting.Native.csproj', 'src\\missing.csproj', 'native project must be in solution'),
    (WB, 'DevelopmentLab = 4', 'DevelopmentLab = 5', 'distinct non-hardware provenance'),
    (WB, 'case WorkbenchInstrumentTier.DevelopmentLab: return "LAB";', 'case WorkbenchInstrumentTier.DevelopmentLab: return "HW";', 'LAB badge missing'),
    (WB, 'new Instrument(AudioAnalyzer, "Audio Analyzer"),\n            new Instrument(NativeChartLab, "ENF Chart Lab"),',
     'new Instrument(NativeChartLab, "ENF Chart Lab"),\n            new Instrument(AudioAnalyzer, "Audio Analyzer"),', 'lab rail position'),
    (APP + 'MainWindow.xaml.cs', 'return new Enf.OcsFFT.App.Views.NativeChartLabWindow();', 'return null;', 'lab window factory'),
    (APP + 'MainWindow.xaml.cs', 'int realCount = totalCount - simCount - labCount;', 'int realCount = totalCount - simCount;', 'inflate real-instrument count'),
    (APP + 'MainWindow.xaml', 'Click="OnNativeChartLab"', 'Click="OnAudioAnalyzer"', 'lab View menu item'),
    (APP + 'MainWindow.xaml', 'ENF Chart Lab remains visible as LAB and uses synthetic data only.',
     'Every visible instrument is real.', 'simulation tooltip'),
    (APP + 'MainWindow.xaml.cs', 'ShowSimInstrumentsCheck.Content = "Show SIM demos (" + simCount + ")";',
     'ShowSimInstrumentsCheck.Content = "Show SIM / Lab demos (" + simCount + ")";', 'simulation toggle'),
    (APP + 'Views/NativeChartLabWindow.cs', 'SYNTHETIC DATA ONLY · NO BOARD INPUT', 'LIVE DATA', 'synthetic-only warning'),
    (APP + 'Views/NativeChartLabWindow.cs', 'ChartLabSamples.AnalogClean()', 'ChartLabSamples.AnalogWithArtifacts()', 'clean and test synthetic fixtures'),
    (APP + 'Views/NativeChartLabWindow.cs', '_chart.PointerChanged += OnPointerChanged;\n            LoadAnalog(false);',
     '_chart.PointerChanged += OnPointerChanged;\n            LoadAnalog(true);', 'clean analog must be the initial fixture'),
    (APP + 'Views/NativeChartLabWindow.cs', 'Analog TEST: intentional peak', 'Analog TEST: peak', 'test artifacts must be explicitly labelled'),
    (APP + 'Views/NativeChartLabWindow.cs', 'zoomIn.Click += delegate { _chart.ZoomIn(); };', '', 'explicit navigation buttons must be wired'),
    (APP + 'Views/NativeChartLabWindow.cs', '(_chart.IsFullView ? "FULL VIEW" : "CUSTOM VIEW")',
     '(_chart.IsFullView ? "CUSTOM VIEW" : "FULL VIEW")', 'full and zoomed view must be distinguished'),
    (APP + 'Views/NativeChartLabWindow.cs', 'Pointer: move over plot (position only; not a measurement).', 'Pointer: move over plot for measurement.', 'pointer must not be presented as a measurement'),
    (APP + 'Views/NativeChartLabWindow.cs', 'if (_chart.Layout == NativeChartLayout.DigitalLanes\n                && _chart.TryGetPointerTime(out x))',
     'if (_chart.Layout == NativeChartLayout.DigitalLanes && _chart.SeriesCount > 1\n                && _chart.TryGetPointerTime(out x))', 'digital pointer must show lane'),
    (APP + 'Views/NativeChartLabWindow.cs', ': " · no visible lanes")', ': " · Y unavailable")', 'hidden digital status'),
    (APP + 'Views/NativeChartLabWindow.cs', '"ENF Chart Lab — Experimental · " + BuildInfo.Id',
     '"ENF Chart Lab — Experimental"', 'lab title must show current build identity'),
    (NATIVE + 'NativeTrace.cs', 'using System;', 'using System;\nusing SciChart.Core;', 'must not depend on SciChart'),
    (NATIVE + 'NativeTrace.cs', 'using System;', 'using System;\n// BoardSession', 'disconnected from hardware'),
    (APP + 'Views/NativeChartLabWindow.cs', 'pair.Click += delegate { LoadPair(); };', '', 'multi-series fixture controls'),
    (APP + 'Views/NativeChartLabWindow.cs', 'ChartLabSamples.DigitalLanes(testGap)',
     'ChartLabSamples.DigitalLanes(false)', 'multi-series fixture controls'),
    (APP + 'Views/NativeChartLabWindow.cs', 'group == 0 ? 0x00FF : (group == 1 ? 0xFF00 : 0xFFFF)',
     'group == 0 ? 0xFF00 : (group == 1 ? 0x00FF : 0xFFFF)', 'multi-series visibility masks'),
    (APP + 'Views/NativeChartLabWindow.cs', '"● B", Solid(0xB7, 0xE8, 0x7B)',
     '"● B", Solid(0x57, 0xD5, 0xEC)', 'multi-series legend'),
    (APP + 'Views/NativeChartLabWindow.cs', 'L08 missing 0.37–0.45 s and break near 0.75 s',
     '16 live lanes', '16-lane test artifacts'),
    (APP + 'Views/ChartLabSamples.cs', 'breaks[96] = true;', 'breaks[96] = false;', '16-lane fixture'),
    (NATIVE + 'NativeChartDocument.cs', 'public const int MaxDigitalLanes = 16;',
     'public const int MaxDigitalLanes = 32;', 'explicit series bounds'),
    (NATIVE + 'NativeChartDocument.cs', 'var copy = (NativeChartSeries[])series.Clone();',
     'var copy = series;', 'copied input'),
    (NATIVE + 'NativeDocumentProjection.cs', 'if ((visibleMask & (1 << i)) == 0) continue;',
     '', 'separate, masked projections'),
    (NATIVE + 'NativeDocumentProjection.cs', 'using System;', 'using System;\nusing SciChart.Core;', 'must not depend on SciChart'),
    (APP + 'Views/NativeChartLabWindow.cs', 'dense.Click += delegate { LoadDense(); };', '', 'dense test fixture'),
    (APP + 'Views/NativeChartLabWindow.cs', 'not a waveform or measurement', 'a measured waveform', 'dense range and detail semantics'),
    (APP + 'Views/ChartLabSamples.cs', 'breaks[49152] = true;', 'breaks[49152] = false;', 'dense fixture must retain'),
    (NATIVE + 'NativeDenseAnalog.cs', 'public const int MaxSamples = 262144;', 'public const int MaxSamples = 262145;', 'dense snapshot must be bounded'),
    (NATIVE + 'NativeDenseAnalog.cs', '_x = (double[])x.Clone();', '_x = x;', 'dense snapshot must be bounded and copied'),
    (NATIVE + 'NativeDenseProjection.cs', 'HasRange = !gap && count > 0;', 'HasRange = count > 0;', 'conservatively suppress gap buckets'),
    (NATIVE + 'NativeDenseProjection.cs', 'public const int MaxBins = 2048;', 'public const int MaxBins = 4096;', 'bound bins'),
    (NATIVE + 'NativeDenseProjection.cs', 'return new NativeDenseView(envelope, null, candidate);', 'return null;', 'safe fallback'),
    (NATIVE + 'NativeDenseProjection.cs', 'using System;', 'using System;\nusing SciChart.Core;', 'must not depend on SciChart'),
    (NATIVE + 'NativeAxisTicks.cs', 'using System;', 'using System;\n// BoardSession', 'disconnected from hardware'),
    (NATIVE + 'NativeGestureMath.cs', 'using System;', 'using System;\nusing SciChart.Core;', 'must not depend on SciChart'),
    (NATIVE + 'NativeGestureMath.cs', 'NativeNavigation.TryPanX(', 'UnusedNavigation.TryPanX(', 'one-axis navigation must be shared'),
    (NATIVE + 'NativeDigitalEdges.cs', 'using System;', 'using System;\n// BoardSession', 'disconnected from hardware'),
    (NATIVE + 'NativeChartSurface.cs', 'StartGesture(e, true);', 'StartGesture(e, false);', 'two-axis left pan'),
    (NATIVE + 'NativeChartSurface.cs', '-dx / 240.0', 'dx / 240.0', 'two-axis left pan'),
    (APP + 'Views/NativeChartLabWindow.cs', '_timeCursors.Click += delegate { _chart.ToggleTimeCursors(); };', '', 'cursor controls'),
    (APP + 'Views/NativeChartLabWindow.cs', '_valueCursors.Click += delegate { _chart.ToggleValueCursors(); };', '', 'cursor controls'),
    (APP + 'Views/NativeChartLabWindow.cs', '_edgeSnap.Click += delegate { _chart.ToggleEdgeSnap(); };', '', 'cursor controls'),
    (APP + 'Views/NativeChartLabWindow.cs', 'Cursor positions only (not signal measurements): ', 'Cursor signal measurements: ', 'position-only warning'),
    (NATIVE + 'NativeDigitalEdges.cs', 'trace.BreakBefore(i) || ', '', 'edge snap must require real adjacent samples'),
    (NATIVE + 'NativeChartSurface.cs', 'digital ? 1.0 : factorY', 'factorY', 'digital row window'),
    (NATIVE + 'NativeChartSurface.cs', 'digital ? 0.0 : shiftY', 'shiftY', 'digital row window'),
    (NATIVE + 'NativeChartSurface.cs', 'bool digital = IsDigital;', 'bool digital = IsDigital && _geometry.Count > 0;', 'digital row window'),
    (NATIVE + 'NativeChartSurface.cs',
     'private bool IsDigital { get { return _document != null && _document.Layout == NativeChartLayout.DigitalLanes; } }',
     'private bool IsDigital { get { return _document != null && _document.Layout == NativeChartLayout.DigitalLanes && _document.Count > 1; } }',
     'digital row window'),
    (NATIVE + 'NativeTimeTicks.cs', 'unit = "µs"; scale = 1e-6;', 'unit = "ms"; scale = 1e-6;', 'time ticks must use span units'),
    (NATIVE + 'NativeTimeTicks.cs', 'parsed <= previous', 'parsed < previous', 'retain precision'),
    (NATIVE + 'NativeTimeTicks.cs', 'ticks.LabelAt(i) + " s"', '"0 s"', 'fall back to seconds'),
    (NATIVE + 'NativePoints.cs', '!NativeTrace.IsFinite(y)', 'false', 'actual finite analog samples'),
    (NATIVE + 'NativePoints.cs', 'after - first > NativeDenseView.MaxDetailSamples', 'false', 'bounded actual finite analog samples'),
    (NATIVE + 'NativeAnnotations.cs', 'public const int MaxAnnotations = 32;', 'public const int MaxAnnotations = 1000;', 'annotations must be bounded'),
    (NATIVE + 'NativeAnnotations.cs', 'var copy = (NativeAnnotation[])items.Clone();', 'var copy = items;', 'annotations must be bounded, copied'),
    (NATIVE + 'NativeAnnotations.cs', 'Math.Max(view.XMin, annotation.Start)', 'annotation.Start', 'annotations must be bounded, copied and clipped'),
    (NATIVE + 'NativeChartSurface.cs', 'private bool _valueAxisRight = true;', 'private bool _valueAxisRight = false;', 'display axes and actual-point modes'),
    (NATIVE + 'NativeChartSurface.cs', 'Math.Min(120.0, _axisGutterExtra + steps * 10.0)', '_axisGutterExtra + steps * 10.0', 'display axes and actual-point modes'),
    (NATIVE + 'NativeChartSurface.cs', 'for (int lane = 0; lane < 4; lane++)', 'for (int lane = 0; lane < 100; lane++)', 'annotation overlays must retain'),
    (APP + 'Views/NativeChartLabWindow.cs', '_analogMode.Click += delegate { _chart.CycleAnalogRenderMode(); };', '', 'display controls'),
    (APP + 'Views/NativeChartLabWindow.cs', 'a palette alone does not provide persistence', 'actual persistence', 'phosphor/annotation limitations'),
    (APP + 'Views/NativeChartLabWindow.cs', 'not signal events or measurements', 'actual signal measurements', 'phosphor/annotation limitations'),
    (NATIVE + 'NativeTimeTicks.cs', 'using System;', 'using System;\nusing SciChart.Core;', 'must not depend on SciChart'),
    (NATIVE + 'NativePoints.cs', 'using System;', 'using System;\n// BoardSession', 'disconnected from hardware'),
    (NATIVE + 'NativeAnnotations.cs', 'using System;', 'using System;\nusing SciChart.Core;', 'must not depend on SciChart'),
    (NATIVE + 'NativeXy.cs', 'public const int MaxSamples = 8192;', 'public const int MaxSamples = 99999;', 'XY pairs must be bounded'),
    (NATIVE + 'NativeXy.cs', '_x = (double[])x.Clone(); _y = (double[])y.Clone();', '_x = x; _y = y;', 'XY pairs must be bounded, copied'),
    (NATIVE + 'NativeXy.cs', 'trace.BreakBefore(i) || !trace.HasPair(i - 1)', 'false', 'without bridging gaps'),
    (NATIVE + 'NativeXy.cs', 'NativeProjection.AddClipped(', 'OtherProjection.AddClipped(', 'without bridging gaps'),
    (APP + 'Views/NativeChartLabWindow.cs', 'xy.Click += delegate { LoadXy(); };', '', 'XY UI must use arbitrary-unit axes'),
    (APP + 'Views/NativeChartLabWindow.cs', 'X and Y are arbitrary units', 'X and Y are volts', 'XY UI must use arbitrary-unit axes'),
    (NATIVE + 'NativeChartSurface.cs', 'if (IsXy) DrawXyLabels(dc, XyTicksFor(_view), plot, dpi);', '', 'XY UI must use arbitrary-unit axes'),
    (NATIVE + 'NativeXy.cs', 'using System;', 'using System;\nusing SciChart.Core;', 'must not depend on SciChart'),
    (NATIVE + 'NativeXy.cs', 'double distance = dx * dx + dy * dy;', 'double distance = dx;', 'XY selection must use nearby original visible pairs'),
    (NATIVE + 'NativeChartSurface.cs', 'NativeXyHitTest.TryNearest(_xyGeometry', 'SomeOtherHitTest.TryNearest(_xyGeometry', 'XY selection must use nearby original visible pairs'),
    (NATIVE + 'NativeChartSurface.cs', '&& !_dragging && _activeCursor == CursorTarget.None', '&& _activeCursor == CursorTarget.None', 'XY selection must use nearby original visible pairs'),
    (NATIVE + 'NativeChartSurface.cs', '_selectedXyIndex = -1; // selections never cross snapshots', '', 'XY selection must use nearby original visible pairs'),
    (APP + 'Views/NativeChartLabWindow.cs', 'original synthetic pair, not a measurement', 'measured signal', 'XY selection must use nearby original visible pairs'),
    (NATIVE + 'NativeXy.cs', 'public const int Columns = 48;', 'public const int Columns = 4800;', 'XY density must count bounded actual visible pairs'),
    (NATIVE + 'NativeXy.cs', 'public const int Rows = 32;', 'public const int Rows = 3200;', 'XY density must count bounded actual visible pairs'),
    (NATIVE + 'NativeXy.cs', 'int count = ++counts[row * Columns + column];', 'int count = 1;', 'XY density must count bounded actual visible pairs'),
    (APP + 'Views/NativeChartLabWindow.cs', '_xyView.Click += delegate { _chart.ToggleXyDensity(); };', '', 'XY density must count bounded actual visible pairs'),
    (APP + 'Views/NativeChartLabWindow.cs', 'relative to the maximum cell count. Not a measurement.', 'measured intensity.', 'XY density must count bounded actual visible pairs'),
    (NATIVE + 'NativeChartSurface.cs', 'NativeXyDensity density = _xyDensityEnabled ? NativeXyDensity.Build(latest) : null;', 'NativeXyDensity density = _xyDensity;', 'XY density must count bounded actual visible pairs'),
    (NATIVE + 'NativeXy.cs', 'public const int MaxFrames = 5;', 'public const int MaxFrames = 500;', 'XY trail must remain bounded'),
    (NATIVE + 'NativeXy.cs', '_frames = (NativeXyTrace[])frames.Clone();', '_frames = frames;', 'XY trail must remain bounded'),
    (NATIVE + 'NativeChartSurface.cs', 'NativeXyFrameGeometry next = NativeXyFrameGeometry.Build(frames, fit);', 'NativeXyFrameGeometry next = null;', 'XY trail must remain bounded'),
    (NATIVE + 'NativeChartSurface.cs', '_xy = frames.FrameAt(frames.Count - 1)', '_xy = frames.FrameAt(0)', 'XY trail must remain bounded'),
    (APP + 'Views/NativeChartLabWindow.cs', 'xyTrailTest.Click += delegate { LoadXyTrail(); };', '', 'XY trail must remain bounded'),
    (APP + 'Views/NativeChartLabWindow.cs', '_xyTrail.Click += delegate { _chart.ToggleXyTrail(); };', '', 'XY trail must remain bounded'),
    (APP + 'Views/NativeChartLabWindow.cs', 'not timed decay or a hardware stream', 'real oscilloscope persistence', 'XY trail must remain bounded'),
    (APP + 'Views/NativeChartLabWindow.cs', 'Only the latest frame is counted', 'All frames counted', 'XY trail must remain bounded'),
    (NATIVE + 'NativeXy.cs', 'public const double MinimumPlotSize = 8.0;', 'public const double MinimumPlotSize = 0.0;', 'XY equal scale must use a centered bounded plot'),
    (NATIVE + 'NativeXy.cs', 'Math.Min(width / view.XSpan, height / view.YSpan)', 'Math.Max(width / view.XSpan, height / view.YSpan)', 'XY equal scale must use a centered bounded plot'),
    (NATIVE + 'NativeChartSurface.cs', 'if (!NativeXyAspect.TryFit(view, available.Width, available.Height, out layout)) return Rect.Empty;', 'return available;', 'XY equal scale must use a centered bounded plot'),
    (NATIVE + 'NativeChartSurface.cs', 'Rect plot = PlotRectBase(view, null);', 'Rect plot = PlotRect(view, null);', 'XY equal scale must use a centered bounded plot'),
    (NATIVE + 'NativeChartSurface.cs', '_xyEqualScale = false;', '', 'XY equal scale must use a centered bounded plot'),
    (APP + 'Views/NativeChartLabWindow.cs', '_xyScale.Click += delegate { _chart.ToggleXyEqualScale(); };', '', 'XY equal scale must use a centered bounded plot'),
    (APP + 'Views/NativeChartLabWindow.cs', 'this is not calibration', 'calibrated data', 'XY equal scale must use a centered bounded plot'),
    (APP + 'Views/NativeChartLabWindow.cs', 'plot too small: enlarge or turn equal scale OFF', 'plot is fine', 'XY equal scale must use a centered bounded plot'),
    (NATIVE + 'NativePersistence.cs', 'public const int MaxFrames = 16;', 'public const int MaxFrames = 17;', 'persistence history must be bounded'),
    (NATIVE + 'NativePersistence.cs', 'time < _frames[Count - 1].Time', 'time > _frames[Count - 1].Time', 'persistence history must be bounded'),
    (NATIVE + 'NativePersistence.cs', 'trace.Mode != NativeTraceMode.Analog', 'trace.Mode != NativeTraceMode.DigitalStep', 'persistence history must be bounded'),
    (NATIVE + 'NativePersistence.cs', 'public const int Columns = 64;', 'public const int Columns = 32;', 'persistence must use absolute timed weights'),
    (NATIVE + 'NativePersistence.cs', 'public const int Rows = 48;', 'public const int Rows = 24;', 'persistence must use absolute timed weights'),
    (NATIVE + 'NativePersistence.cs', 'trace.BreakBefore(i)', 'false', 'persistence must use absolute timed weights'),
    (NATIVE + 'NativePersistence.cs', 'if (gaps[col]) { masked++; continue; }', 'if (gaps[col]) { masked++; }', 'persistence must use absolute timed weights'),
    (NATIVE + 'NativePersistence.cs', 'Math.Exp(-Math.Log(2.0) * (now - frame.Time) / halfLife)', '1.0', 'persistence must use absolute timed weights'),
    (APP + 'Views/NativeChartLabWindow.cs', 'persistenceTest.Click += delegate { LoadPersistence(); };', '', 'persistence lab display must reproject'),
    (NATIVE + 'NativeChartSurface.cs', 'if (_persistenceMap != null) DrawPersistence(dc, plot, _persistenceMap);', 'if (_persistenceMap != null) { }', 'persistence lab display must reproject'),
    (APP + 'Views/NativeChartLabWindow.cs', 'Stopwatch.StartNew()', 'DateTime.Now', 'synthetic playback must use monotonic host time'),
    (APP + 'Views/NativeChartLabWindow.cs', '_persistenceTimer.Tick -= OnPersistenceTick;', '', 'synthetic playback must use monotonic host time'),
    (APP + 'Views/NativeChartLabWindow.cs', 'if (!_chart.IsPersistence && _persistenceHistory != null) StopPersistence();', '', 'synthetic playback must use monotonic host time'),
    (APP + 'Views/NativeChartLabWindow.cs', 'now >= previous && now <= NativeTrace.CoordinateLimit', 'now >= 0 && now <= NativeTrace.CoordinateLimit', 'playback must reject reversed/stale updates'),
    (APP + 'Views/NativeChartLabWindow.cs', 'if (!_persistenceTimer.IsEnabled || _persistenceHistory == null || !_chart.IsPersistence)', 'if (_persistenceHistory == null || !_chart.IsPersistence)', 'playback must reject reversed/stale updates'),
    (NATIVE + 'NativeChartSurface.cs', 'if (now < _persistenceTime) throw', 'if (now < -1) throw', 'playback must reject reversed/stale updates'),
    (APP + 'Views/NativeChartLabWindow.cs', 'not acquisition; not a measurement', 'actual acquisition and measurement', 'playback must reject reversed/stale updates'),
    (APP + 'Views/NativeChartLabWindow.cs', '_persistenceRun.Click += delegate { TogglePersistenceInput(); };', '', 'persistence controls must separate held input'),
    (APP + 'Views/NativeChartLabWindow.cs', '_persistenceDecay.Click += delegate { CyclePersistenceDecay(); };', '', 'persistence controls must separate held input'),
    (APP + 'Views/NativeChartLabWindow.cs', '_persistenceClear.Click += delegate { ClearPersistence(); };', '', 'persistence controls must separate held input'),
    (APP + 'Views/NativeChartLabWindow.cs', '_persistenceControls.Visibility = activePersistence ? Visibility.Visible : Visibility.Collapsed;', '_persistenceControls.Visibility = Visibility.Visible;', 'persistence controls must separate held input'),
    (APP + 'Views/NativeChartLabWindow.cs', 'HOLD stops new synthetic sweeps but host-time decay continues.', 'HOLD freezes time.', 'persistence controls must separate held input'),
    (APP + 'Views/NativeChartLabWindow.cs', 'NO FADE is still limited to 16 sweeps.', 'NO FADE is unlimited.', 'persistence controls must separate held input'),
    (NATIVE + 'NativePersistence.cs', '!DistinctEdges(view.XMin, view.XSpan, Columns)', 'false', 'persistence inspection must preserve masked uncertainty'),
    (NATIVE + 'NativePersistence.cs', '!DistinctEdges(view.YMin, view.YSpan, Rows)', 'false', 'persistence inspection must preserve masked uncertainty'),
    (NATIVE + 'NativeChartSurface.cs', 'if (!gap) weight = _persistenceMap.WeightAt(column, row);', 'weight = _persistenceMap.WeightAt(column, row);', 'persistence inspection must preserve masked uncertainty'),
    (NATIVE + 'NativeChartSurface.cs', 'else if (selectPersistence) SelectPersistenceCell(pos);', '', 'persistence inspection must preserve masked uncertainty'),
    (NATIVE + 'NativeChartSurface.cs', 'DrawSelectedPersistenceCell(dc, plot);', '', 'persistence inspection must preserve masked uncertainty'),
    (APP + 'Views/NativeChartLabWindow.cs', 'MASKED GAP (weight unknown)', 'ZERO HITS', 'persistence inspection must preserve masked uncertainty'),
    (APP + 'Views/NativeChartLabWindow.cs', 'approximate display bin, not a measurement', 'actual measurement', 'persistence inspection must preserve masked uncertainty'),
    (NATIVE + 'NativePersistence.cs', '_history.FrameAt(_history.Count - 1).Trace', '_history.FrameAt(0).Trace', 'latest persistence points must use the latest retained sweep'),
    (NATIVE + 'NativePersistence.cs', 'NativePointProjection.Build(latest, _view)', 'NativePointProjection.Build(latest, default(NativeViewport))', 'latest persistence points must use the latest retained sweep'),
    (NATIVE + 'NativePersistence.cs', 'if (_gaps[Bin(point.X, Columns)]) { masked++; continue; }', 'if (_gaps[Bin(point.X, Columns)]) { masked++; }', 'latest persistence points must use the latest retained sweep'),
    (APP + 'Views/NativeChartLabWindow.cs', '_persistenceOverlay.Click += delegate { _chart.TogglePersistenceOverlay(); };', '', 'latest persistence points must use the latest retained sweep'),
    (NATIVE + 'NativeChartSurface.cs', 'DrawPersistenceGapBands(dc, plot, _persistenceMap);', '', 'latest persistence points must use the latest retained sweep'),
    (APP + 'Views/NativeChartLabWindow.cs', 'they do not fade and masked columns stay hidden', 'they fade and gaps are connected', 'latest persistence points must use the latest retained sweep'),
]


def main():
    baseline = contract.check()
    if baseline:
        print('BASELINE FAIL:', baseline)
        return 1
    caught = 0
    for path, old, new, expected in CASES:
        text = (ROOT / path).read_text(encoding='utf-8-sig')
        if text.count(old) != 1:
            print('INVALID MUTANT:', path, old)
            return 1
        issues = contract.check({path: text.replace(old, new, 1)})
        if not any(expected in issue for issue in issues):
            print('MUTANT ESCAPED:', path, expected, issues)
            return 1
        caught += 1
    print('NATIVE CHART STATIC GUARDS: {}/{} caught; 0 invalid.'.format(caught, len(CASES)))
    return 0


if __name__ == '__main__':
    sys.exit(main())
