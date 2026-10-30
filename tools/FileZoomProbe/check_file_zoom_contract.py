#!/usr/bin/env python3
"""Structural file-Zoom safety guard. It does not exercise WPF/SciChart."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'CaptureGapProbe'))
from check_scope_stub import extract_method

FILES = {
    'selector': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureZoomRange.cs',
    'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CaptureZoomRangeTests.cs',
    'registry': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs',
    'scope': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs',
    'fixture': 'tools/LazyCaptureProbe/ScopeChecks.template',
    'generator': 'tools/LazyCaptureProbe/generate_scope_checks.py',
    'runner': 'tools/FileZoomProbe/Program.cs',
    'project': 'tools/FileZoomProbe/FileZoomProbe.csproj',
    'oracle': 'tools/FileZoomProbe/check_zoom_oracle.py',
}


def read_sources(root=ROOT):
    return {key: (root / rel).read_text(encoding='utf-8-sig') for key, rel in FILES.items()}


def ordered(text, *parts):
    offset = 0
    for part in parts:
        found = text.find(part, offset)
        if found < 0:
            return False
        offset = found + len(part)
    return True


def check(source):
    problems = []
    def need(ok, label):
        if not ok:
            problems.append(label)
    try:
        selection = extract_method(source['selector'], 'public static bool TrySelect(')
        for token in ('sampleCount < 2', 'sampleRateHz <= 0', '!IsFinite(sampleRateHz)', '!IsFinite(t0Seconds)',
                      '!IsFinite(lastTime)', 'lastTime <= t0Seconds', '!IsFinite(cursorA)', '!IsFinite(cursorB)',
                      'Math.Min(cursorA, cursorB)', 'Math.Max(cursorA, cursorB)',
                      'high < t0Seconds || low > lastTime', 'Math.Max(low, t0Seconds)', 'Math.Min(high, lastTime)',
                      '!IsFinite(firstPosition) || !IsFinite(lastPosition)', 'MidpointRounding.AwayFromZero',
                      'last <= first', 'length = last - first + 1'):
            need(token in selection, 'range selector: ' + token)
        need(ordered(selection, 'if (!useCursors)', 'sampleCount / 8', 'return true;',
                     '!IsFinite(cursorA)', 'Math.Round(firstPosition', 'length = last - first + 1'),
             'range selection must isolate default, validate, round and include endpoints')
        scope = source['scope']
        draw = extract_method(scope, 'private void DrawFileZoom(')
        for token in ('DisplayMode != 0', 'ch != 0', '!_deepWindowFullRate', '_deepWindowFileStart < 0',
                      'double[] data = _deepWindow[0]', 'CaptureData windowOwner = _loadedCapture', 'double fs = windowOwner.SampleRateHz',
                      'CaptureZoomRange.TrySelect(data.Length, fs, _lastWindowT0, cursors',
                      '_cursorTimeA, _cursorTimeB', 'length > MaxWindowSamples',
                      'windowIsLazy ? _loadedBigCount', 'data.LongLength > fileCount - windowFileStart',
                      'checked(windowFileStart + start)', 'CaptureGapBoundaries.ForWindow(windowOwner, fileCount, selectedFileStart, length)',
                      'CaptureTraceProjection.ContainsNonFinite(view)', 'CaptureTraceProjection.MaxBuckets',
                      'ScopeZoomChart.SetCaptureTraceData(0', 'only declared gaps are known',
                      'catch (Exception ex)', 'RefuseFileZoom(ex.Message)'):
            need(token in draw, 'file zoom: ' + token)
        need('if (!_deepWindowFullRate || _deepWindowFileStart < 0 || _deepWindow[0] == null)' in draw,
             'file Zoom must refuse a non-full-rate window before reading it')
        need('"%DRAW_FILE_ZOOM%": "private void DrawFileZoom("' in source['generator'],
             'generator must map the file Zoom method explicitly')
        need(ordered(draw, 'length > MaxWindowSamples', 'CaptureGapBoundaries.ForWindow(',
                     'new double[length]', 'Array.Copy(data, start, _zoomScratch, 0, length)',
                     'CaptureTraceProjection.ContainsNonFinite(view)', 'ScopeZoomChart.SetCaptureTraceData(',
                     'UpdateTraceNotices()'),
             'limit and complete ledger must precede scratch allocation and gap-aware handoff')
        top = extract_method(scope, 'private void DrawZoom()')
        need(ordered(top, 'bool fileOwner = !_running && _loadedCapture != null', 'if (fileOwner)',
                     '_enable[0].IsChecked == true ? 0 : -1', 'DrawFileZoom(fileChannel)', 'return;',
                     'int ch = FirstEnabledChannel()', '_deepBuffer'),
             'file CH1 checkbox must own file Zoom; live selection must still use acquired sources')
        refuse = extract_method(scope, 'private void RefuseFileZoom(')
        need(ordered(refuse, 'ScopeZoomChart.ClearAll()', '_zoomTraceNote = "File Zoom unavailable:',
                     'UpdateTraceNotices()'), 'refusal must detach stale plot and publish its independent reason')
        refresh = extract_method(scope, 'private void RefreshFileZoom()')
        need('_zoomOn && !_running && _loadedCapture != null' in refresh and 'DrawZoom()' in refresh,
             'stopped file refresh must not change live rendering')
        for signature in ('private void OnCursorsChanged(', 'private void OnChartCursorMoved(',
                          'private void OnEnableToggled(', 'private void OnDisplayModeChanged('):
            method = extract_method(scope, signature)
            need('RefreshFileZoom()' in method, 'owner interaction refresh: ' + signature)
        mode = extract_method(scope, 'private void OnDisplayModeChanged(')
        need(ordered(mode, 'ResetDisplayBuffers()', 'RefreshFileZoom()'),
             'display change refresh must observe a retired persistence window')
        toggle = extract_method(scope, 'private void OnZoomToggle(')
        need(ordered(toggle, 'if (_zoomOn) DrawZoom()', 'ScopeZoomChart.ClearAll()',
                     '_zoomTraceNote = null', 'UpdateTraceNotices()'),
             'Zoom toggle must draw immediately or clear its own line and note')
        for signature in ('private void BeginLiveView()', 'private void OnClear('):
            method = extract_method(scope, signature)
            need(ordered(method, '_loadedCapture = null', '_zoomTraceNote = null',
                         'ScopeZoomChart.ClearAll()', 'UpdateTraceNotices()'),
                 'file owner retirement clears Zoom: ' + signature)
        note = extract_method(scope, 'private void UpdateTraceNotices()')
        need('_zoomOn && _zoomTraceNote != null' in note and '+ _zoomTraceNote' in note
             and '_fileTraceNote' in note and '_refDisplayNote' in note,
             'Zoom, primary and reference warnings remain separately owned')
        need('CaptureZoomRangeTests.Run' in source['registry'], 'selector tests registered')
        for number in range(70, 72):
            need('CAP-D%d:' % number in source['tests'], 'Core group D%d' % number)
        for number in range(72, 78):
            need('CAP-D%d:' % number in source['fixture'], 'fake Scope group D%d' % number)
        for marker in ('%FIRST_ENABLED%', '%DRAW_ZOOM%', '%DRAW_FILE_ZOOM%', '%REFUSE_FILE_ZOOM%', '%REFRESH_FILE_ZOOM%',
                       '%CURSORS_CHANGED%', '%CHART_CURSOR_MOVED%', '%ENABLE_TOGGLED%'):
            need(marker in source['fixture'] and marker in source['generator'], 'source-extracted fixture: ' + marker)
        for token in ('coreMinimum = { 9, 18, 0, 0, 0, 0, 0, 0 }',
                      'fakeMinimum = { 0, 0, 7, 6, 5, 4, 12, 8 }',
                      'result.Failed == 0', 'fakeFailed == 0', 'corePins[i] >= coreMinimum[i]',
                      'fake >= fakeMinimum[i]', 'CAP-D70..D77 PASS'):
            need(token in source['runner'], 'runner minimum/gate: ' + token)
        project = ET.fromstring(source['project'])
        compiles = [e.attrib.get('Include', '') for e in project.iter('Compile')]
        refs = [e.attrib.get('Include', '') for e in project.iter('ProjectReference')]
        need(any('LazyCaptureProbe/ScopeChecks.generated.cs' in item for item in compiles)
             and any('OcsFFT.Core.csproj' in item for item in refs),
             'runner must compile actual extracted handlers and Core')
        for token in ('from fractions import Fraction', 'Fraction.from_float', 'def direct(',
                      "'--oracle'", 'math.isfinite', 'default=12000'):
            need(token in source['oracle'], 'independent oracle: ' + token)
    except Exception as ex:
        problems.append('guard could not examine source: %r' % (ex,))
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems:
            print('FAIL:', problem)
        return 1
    print('FILE ZOOM CONTRACT PASS (structural, not WPF)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
