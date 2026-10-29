#!/usr/bin/env python3
"""Mutate source strings in memory only to exercise the structural guard."""
from check_file_seam_contract import read_sources, check
from pathlib import Path
import importlib.util
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'CaptureGapProbe'))
from check_scope_stub import extract_method


def changed(source, key, old, new, method=None, all_matches=False):
    data = dict(source)
    text = data[key]
    target = extract_method(text, method) if method else text
    if old not in target or (not all_matches and target.count(old) != 1):
        raise ValueError('mutation anchor missing/ambiguous: ' + key + ' / ' + old)
    altered = target.replace(old, new) if all_matches else target.replace(old, new, 1)
    data[key] = text.replace(target, altered, 1) if method else altered
    return data


def main():
    baseline = read_sources()
    faults = check(baseline)
    if faults:
        print('Baseline guard failed:', faults)
        return 1
    create = 'public static CaptureTracePoints Create('
    sliced = 'public static int[] SliceSeams('
    chart = 'public int SetCaptureTraceData('
    arm = 'private void ArmCaptureTraceMode('
    restore = 'private void RestoreCaptureTraceMode('
    draw = 'private void DrawFileWindowTrace('
    reference = 'private void DrawReference()'
    cases = [
        ('projection hard cap', 'projection', 'MaxBuckets = 4096', 'MaxBuckets = 8192', None, False),
        ('seam ordering', 'projection', 'seam <= previous || seam >= samples.Length', 'false', create, False),
        ('last time overflow', 'projection', 'double.IsInfinity(lastTime)', 'false', create, False),
        ('internal seam', 'projection', 'seams[seamAt] > first', 'false', create, False),
        ('nonfinite hide', 'projection', 'if (inside || nonFinite || !any)', 'if (inside || !any)', create, False),
        ('hidden bucket', 'projection', 'y[w] = y[w + 1] = y[w + 2] = y[w + 3] = double.NaN', 'y[w] = 0', create, False),
        ('edge break', 'projection', 'edge ? double.NaN : samples[first]', 'samples[first]', create, False),
        ('extrema order', 'projection', 'Math.Min(minAt, maxAt)', 'minAt', create, False),
        ('slice ordering', 'projection', 'seam <= previous || seam >= sampleCount', 'false', sliced, False),
        ('slice local mapping', 'projection', 'seams[i] - start', 'seams[i]', sliced, False),
        ('chart cap', 'chart', 'MaxAppendPoints /', 'MaxAppendPoints +', chart, False),
        ('chart arm', 'chart', 'ArmCaptureTraceMode(line)', 'CheckLine(line)', chart, False),
        ('chart mirror', 'chart', 'InvalidateMirror(line)', 'CheckLine(line)', chart, False),
        ('resampling mode', 'chart', 'ResamplingMode.None', 'ResamplingMode.Auto', arm, False),
        ('NaN drawing', 'chart', 'DrawNaNAs = LineDrawMode.Gaps', 'DrawNaNAs = LineDrawMode.ClosedLines', arm, False),
        ('detach before restore', 'chart', '_lines[line].DataSeries = null', '_streaming = false', restore, False),
        ('static restore', 'chart', 'RestoreCaptureTraceMode(line)', 'CheckLine(line)',
         'public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)', False),
        ('XY restore', 'chart', 'RestoreCaptureTraceMode(line)', 'CheckLine(line)', 'public void SetParametricData(', False),
        ('stream restore', 'chart', 'RestoreCaptureTraceMode(i)', 'CheckLine(i)', 'public void BeginStream(int fifoCapacity, int renderFifoCapacity)', False),
        ('clear restore', 'chart', 'RestoreCaptureTraceMode(i)', 'CheckLine(i)', 'public void ClearAll()', False),
        ('ledger mapping', 'scope', 'CaptureGapBoundaries.ForWindow(', 'UnprotectedWindow(', draw, False),
        ('refusal clears primary', 'scope', 'ScopeChart.ClearLine(0)', 'ScopeChart.ClearLine(1)', draw, False),
        ('persistent update', 'scope', 'finally { UpdateTraceNotices(); }', 'finally { }', draw, False),
        ('alternate display caveat', 'scope', 'X-Y/persistence, Math, meter and zoom are not seam-aware',
         'all displays are safe', draw, True),
        ('empty owner reference warning', 'scope', '_refDisplayNote = null; // ClearAll also detaches a previously drawn reference',
         '_refDisplayNote = "stale";', 'private void DisplayLoadedCapture()', False),
        ('full owner routes', 'scope', 'DrawFileWindowTrace(view, viewStart, fs, t0)', 'DrawPlain(view)', 'private void DisplayLoadedCapture()', False),
        ('Go routes', 'scope', 'DrawFileWindowTrace(view, start, fs, t0)', 'DrawPlain(view)', 'private void OnGoSample(', False),
        ('lazy trigger routes', 'scope', 'DrawFileWindowTrace(view, start, fs, t0)', 'DrawPlain(view)', 'private bool ApplyLazyTriggerWindow(', False),
        ('reference slice', 'scope', 'CaptureTraceProjection.SliceSeams(_refSeams, _refSamples.Length, viewStart, view.Length)',
         'CaptureTraceProjection.SliceSeams(_refSeams, _refSamples.Length, 0, view.Length)', reference, False),
        ('sparse warning', 'scope', 'Sparse reference may bridge declared gaps', 'Sparse reference', reference, False),
        ('warning XAML', 'xaml', 'x:Name="CaptureTraceHint"', 'x:Name="RemovedTraceHint"', None, False),
        ('warning independent', 'scope', 'CaptureTraceHint.Text = text', 'ConfigHint.Text = text', 'private void UpdateTraceNotices()', False),
        ('Zoom caveat', 'scope', 'File Zoom is not seam-aware', 'File Zoom is safe', 'private void UpdateTraceNotices()', False),
        ('Zoom toggle', 'scope', 'UpdateTraceNotices();', 'return;', 'private void OnZoomToggle(', False),
        ('clear owner', 'scope', '_fileTraceNote = null', '_fileTraceNote = "stale"', 'private void OnClear(', False),
        ('Core registration', 'registry', 'CaptureTraceProjectionTests.Run', 'RemovedProjectionTests.Run', None, False),
        ('chart test group', 'chart_fixture', 'CAP-D66:', 'REMOVED:', None, True),
        ('Scope test group', 'scope_fixture', 'CAP-D68:', 'REMOVED:', None, True),
        ('minimum fake tests', 'runner', 'fakeMinimum = { 0, 0, 0, 0, 15, 6, 14, 11 }',
         'fakeMinimum = { 0, 0, 0, 0, 0, 0, 0, 0 }', None, False),
        ('section gate', 'runner', 'result.Failed == 0', 'true', None, True),
        ('independent oracle invariant', 'oracle', 'declared seam bridged', 'none', None, False),
    ]
    killed = 0
    for label, key, old, new, method, all_matches in cases:
        try:
            altered = changed(baseline, key, old, new, method, all_matches)
            problems = check(altered)
            if not problems:
                print('SURVIVED:', label)
                continue
            killed += 1
        except Exception as ex:
            print('INVALID:', label, repr(ex))
    # R251h previously counted construction calls globally. Exercise the
    # updated historical guard with each real site removed in isolation.
    root = Path(__file__).resolve().parents[2]
    spec = importlib.util.spec_from_file_location('static_distribution_guard', root / 'tools' / 'static_checks.py')
    static = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(static)
    actual_chart = baseline['chart']
    static.read_text = lambda path: actual_chart.encode('utf-8')
    distribution_ok = not static.check_r251h_distribution()
    sites = ('public void BeginStream(int fifoCapacity, int renderFifoCapacity)',
             'private XyDataSeries<double, double> EnsureStreamSeries(',
             'public void RestartStreamKeepingSeries(', 'public int SetCaptureTraceData(')
    for signature in sites:
        mutant = changed(baseline, 'chart', 'ApplyStreamDistributionLaw(series);', 'CheckLine(0);', signature)['chart']
        static.read_text = lambda path, value=mutant: value.encode('utf-8')
        if distribution_ok and static.check_r251h_distribution():
            killed += 1
        else:
            print('SURVIVED: historical distribution guard', signature)
    total = len(cases) + len(sites)
    print('FILE SEAM STATIC GUARD PROBES %s: %d/%d' %
          ('PASS' if killed == total else 'FAIL', killed, total))
    return 0 if killed == total else 1


if __name__ == '__main__':
    raise SystemExit(main())
