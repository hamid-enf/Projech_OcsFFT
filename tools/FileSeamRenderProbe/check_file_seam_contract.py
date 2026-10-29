#!/usr/bin/env python3
"""Structural regression guard for declared-seam file rendering; not a WPF test."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'CaptureGapProbe'))
from check_scope_stub import extract_method

FILES = {
    'projection': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureTraceProjection.cs',
    'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CaptureTraceProjectionTests.cs',
    'registry': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs',
    'chart': 'OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs',
    'scope': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs',
    'xaml': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml',
    'scope_fixture': 'tools/LazyCaptureProbe/ScopeChecks.template',
    'chart_fixture': 'tools/FileSeamRenderProbe/ChartChecks.template',
    'runner': 'tools/FileSeamRenderProbe/Program.cs',
    'oracle': 'tools/FileSeamRenderProbe/check_projection_oracle.py',
}


def read_sources(root=ROOT):
    return {key: (root / rel).read_text(encoding='utf-8-sig') for key, rel in FILES.items()}


def ordered(text, *parts):
    pos = 0
    for part in parts:
        i = text.find(part, pos)
        if i < 0:
            return False
        pos = i + len(part)
    return True


def check(source):
    problems = []
    def need(ok, name):
        if not ok: problems.append(name)
    try:
        projection, chart, scope = source['projection'], source['chart'], source['scope']
        create = extract_method(projection, 'public static CaptureTracePoints Create(')
        sliced = extract_method(projection, 'public static int[] SliceSeams(')
        for token in ('MaxBuckets = 4096', 'PointsPerBucket = 4'):
            need(token in projection, 'bounded projection: ' + token)
        for token in ('maxBuckets > MaxBuckets', 'seam <= previous || seam >= samples.Length',
                      'double.IsInfinity(lastTime)', 'seams[seamAt] > first', 'if (inside || nonFinite || !any)',
                      'y[w] = y[w + 1] = y[w + 2] = y[w + 3] = double.NaN',
                      'edge ? double.NaN : samples[first]', 'Math.Min(minAt, maxAt)', 'Math.Max(minAt, maxAt)'):
            need(token in create, 'projection safety: ' + token)
        for token in ('seam <= previous || seam >= sampleCount', 'seam > start && seam < end', 'seams[i] - start'):
            need(token in sliced, 'reference seam slicing: ' + token)
        capture = extract_method(chart, 'public int SetCaptureTraceData(')
        need(ordered(capture, 'MaxAppendPoints /', 'CaptureTraceProjection.Create(', 'AppendCapped(',
                     'ArmCaptureTraceMode(line)', '_lines[line].DataSeries = series', 'InvalidateMirror(line)'),
             'chart must cap before projection, append unchanged, arm, attach and invalidate mirror')
        arm = extract_method(chart, 'private void ArmCaptureTraceMode(')
        for token in ('if (!_captureTraceMode[line])', '_captureTraceSavedResampling[line]', '_captureTraceSavedNaNMode[line]',
                      'ResamplingMode.None', 'DrawNaNAs = LineDrawMode.Gaps'):
            need(token in arm, 'chart NaN policy: ' + token)
        restore = extract_method(chart, 'private void RestoreCaptureTraceMode(')
        need(ordered(restore, '_lines[line].DataSeries = null', '_captureTraceSavedResampling[line]',
                     '_captureTraceSavedNaNMode[line]', '_captureTraceMode[line] = false'),
             'restore must detach gap series before reinstating saved modes')
        for signature in ('public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)',
                          'public void SetParametricData(', 'public void BeginStream(int fifoCapacity, int renderFifoCapacity)',
                          'public void RestartStreamKeepingSeries(', 'private XyDataSeries<double, double> EnsureStreamSeries(',
                          'public void ClearLine(', 'public void ClearAll()'):
            need('RestoreCaptureTraceMode(' in extract_method(chart, signature), 'mode restoration: ' + signature)
        distribution = extract_method(chart, 'private static void ApplyStreamDistributionLaw(')
        need('ContainsNaN = true' in distribution and 'IsEvenlySpaced = false' in distribution,
             'series must declare NaN and uneven spacing')
        draw = extract_method(scope, 'private void DrawFileWindowTrace(')
        need(ordered(draw, 'CaptureGapBoundaries.ForWindow(', 'CaptureTraceProjection.ContainsNonFinite(',
                     'ScopeChart.SetCaptureTraceData(', 'catch (Exception ex)', 'ScopeChart.ClearLine(0)',
                     'finally { UpdateTraceNotices(); }'),
             'main file line must validate ledger, route gaps, refuse bad data and update persistent notice')
        need('X-Y/persistence, Math, meter and zoom are not seam-aware' in draw,
             'alternate displays and analysis must not be described as seam-aware')
        empty = extract_method(scope, 'private void DisplayLoadedCapture()')
        need(ordered(empty, 'if (_loadedCapture.Samples == null || _loadedCapture.Samples.Length == 0)',
                     '_fileTraceNote = null', '_refDisplayNote = null', 'UpdateTraceNotices()', 'ScopeChart.ClearAll()'),
             'empty file must retire warnings for both lines before clearing the chart')
        for signature, args in (('private void DisplayLoadedCapture()', 'view, viewStart, fs, t0'),
                                ('private void OnGoSample(', 'view, start, fs, t0'),
                                ('private bool ApplyLazyTriggerWindow(', 'view, start, fs, t0')):
            need('DrawFileWindowTrace(' + args + ')' in extract_method(scope, signature), 'file path seam routing: ' + signature)
        reference = extract_method(scope, 'private void DrawReference()')
        need(ordered(reference, 'int viewStart = 0', 'viewStart = (int)start',
                     'CaptureTraceProjection.SliceSeams(_refSeams, _refSamples.Length, viewStart, view.Length)',
                     'ScopeChart.SetCaptureTraceData(4', 'ScopeChart.ClearLine(4)', 'UpdateTraceNotices()'),
             'reference slice must map its own seams and refuse invalid projection')
        need('Sparse reference may bridge declared gaps' in reference, 'sparse reference warning')
        lazy = extract_method(scope, 'private void DisplayLazyCapture()')
        need('Sparse preview may bridge declared gaps' in lazy and 'UpdateTraceNotices()' in lazy, 'sparse primary warning')
        update = extract_method(scope, 'private void UpdateTraceNotices()')
        need('CaptureTraceHint.Text = text' in update and 'CaptureTraceHint.Visibility' in update
             and '_fileTraceNote' in update and '_refDisplayNote' in update and 'ConfigHint.Text' not in update,
             'warning must persist separately from transient status text')
        need('_zoomOn && !_running && _loadedCapture != null' in update
             and 'File Zoom is not seam-aware' in update,
             'file Zoom needs a warning even when its main window has no internal seam')
        need('UpdateTraceNotices()' in extract_method(scope, 'private void OnZoomToggle('),
             'toggling Zoom must refresh the independent warning')
        xml = ET.fromstring(source['xaml'])
        ns = '{http://schemas.microsoft.com/winfx/2006/xaml}'
        hints = [e for e in xml.iter() if e.attrib.get(ns + 'Name') == 'CaptureTraceHint']
        need(len(hints) == 1 and hints[0].attrib.get('TextWrapping') == 'Wrap'
             and hints[0].attrib.get('Visibility') == 'Collapsed', 'independent warning must exist in XAML')
        for signature in ('private void BeginLiveView()', 'private void OnClear('):
            method = extract_method(scope, signature)
            need('_fileTraceNote = null' in method and '_refDisplayNote = null' in method
                 and 'UpdateTraceNotices()' in method, 'retire warnings with owner: ' + signature)
        need('CaptureTraceProjectionTests.Run' in source['registry'], 'projection tests registered')
        for i in range(62, 66): need('CAP-D%d:' % i in source['tests'], 'Core group D%d' % i)
        for i in range(67, 70): need('CAP-D%d:' % i in source['scope_fixture'], 'fake Scope group D%d' % i)
        for token in ('CAP-D66:', 'SetCaptureTraceData(', 'SetParametricData(', 'BeginStream(', 'ClearAll()'):
            need(token in source['chart_fixture'], 'fake chart coverage: ' + token)
        for token in ('coreMinimum = { 5, 6, 12, 7, 0, 0, 0, 0 }',
                      'fakeMinimum = { 0, 0, 0, 0, 15, 6, 14, 11 }',
                      'result.Failed == 0', 'corePins[i] >= coreMinimum[i]', 'fake >= fakeMinimum[i]',
                      'CAP-D62..D69 PASS'):
            need(token in source['runner'], 'runner minimum/gate: ' + token)
        for token in ('def direct(', "'--oracle'", 'declared seam bridged', 'math.isfinite', 'default=4000'):
            need(token in source['oracle'], 'independent oracle: ' + token)
    except Exception as ex:
        problems.append('guard could not examine source: %r' % (ex,))
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems: print('FAIL:', problem)
        return 1
    print('FILE SEAM CONTRACT PASS (structural, not WPF)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
