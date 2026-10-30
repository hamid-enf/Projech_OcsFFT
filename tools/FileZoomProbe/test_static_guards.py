#!/usr/bin/env python3
"""Exercise the structural guard with in-memory mutations, not runtime tests."""
from pathlib import Path
import sys
from check_file_zoom_contract import read_sources, check

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'CaptureGapProbe'))
from check_scope_stub import extract_method


def changed(source, key, old, new, signature=None, all_matches=False):
    data = dict(source)
    text = data[key]
    target = extract_method(text, signature) if signature else text
    if old not in target or (not all_matches and target.count(old) != 1):
        raise ValueError('missing/ambiguous mutation anchor: ' + key + ' / ' + old)
    mutated = target.replace(old, new) if all_matches else target.replace(old, new, 1)
    data[key] = text.replace(target, mutated, 1) if signature else mutated
    return data


def main():
    baseline = read_sources()
    faults = check(baseline)
    if faults:
        print('Baseline guard failed:', faults)
        return 1
    select = 'public static bool TrySelect('
    zoom = 'private void DrawFileZoom('
    top = 'private void DrawZoom()'
    cases = [
        ('one sample allowed', 'selector', 'sampleCount < 2', 'sampleCount < 1', select, False),
        ('nonfinite rate allowed', 'selector', '!IsFinite(sampleRateHz)', 'false', select, False),
        ('nonfinite origin allowed', 'selector', '!IsFinite(t0Seconds)', 'false', select, False),
        ('overflowing time allowed', 'selector', '!IsFinite(lastTime)', 'false', select, False),
        ('collapsed time allowed', 'selector', 'lastTime <= t0Seconds', 'lastTime < t0Seconds', select, False),
        ('default unbounded', 'selector', 'sampleCount / 8', 'sampleCount', select, False),
        ('cursor A unchecked', 'selector', '!IsFinite(cursorA)', 'false', select, False),
        ('cursor B unchecked', 'selector', '!IsFinite(cursorB)', 'false', select, False),
        ('cursor outside accepted', 'selector', 'high < t0Seconds || low > lastTime', 'false', select, False),
        ('wrong endpoint rounding', 'selector', 'MidpointRounding.AwayFromZero', 'MidpointRounding.ToEven', select, True),
        ('collapsed cursor accepted', 'selector', 'last <= first', 'last < first', select, False),
        ('exclusive end', 'selector', 'length = last - first + 1', 'length = last - first', select, False),
        ('XY accepted', 'scope', 'DisplayMode != 0', 'false', zoom, False),
        ('wrong channel accepted', 'scope', 'ch != 0', 'false', zoom, False),
        ('sparse accepted', 'scope', 'if (!_deepWindowFullRate', 'if (false', zoom, False),
        ('wrong window', 'scope', 'double[] data = _deepWindow[0]', 'double[] data = _loadedCapture.Samples', zoom, False),
        ('wrong origin', 'scope', 'CaptureZoomRange.TrySelect(data.Length, fs, _lastWindowT0, cursors',
         'CaptureZoomRange.TrySelect(data.Length, fs, 0, cursors', zoom, False),
        ('cap removed', 'scope', 'length > MaxWindowSamples', 'false', zoom, False),
        ('extent unchecked', 'scope', 'data.LongLength > fileCount - windowFileStart', 'false', zoom, False),
        ('file coordinates wrong', 'scope', 'checked(windowFileStart + start)', 'start', zoom, False),
        ('ledger bypassed', 'scope', 'CaptureGapBoundaries.ForWindow(windowOwner, fileCount, selectedFileStart, length)',
         'new int[0]', zoom, False),
        ('nonfinite bridged', 'scope', 'CaptureTraceProjection.ContainsNonFinite(view)', 'false', zoom, False),
        ('projection removed', 'scope', 'ScopeZoomChart.SetCaptureTraceData(0', 'ScopeZoomChart.SetLineData(0', zoom, False),
        ('allocation no longer bounded', 'scope', 'new double[length]', 'new double[2]', zoom, False),
        ('continuity warning dropped', 'scope', 'only declared gaps are known', 'no gaps', zoom, True),
        ('file becomes ring', 'scope', 'DrawFileZoom(fileChannel)', 'DrawLiveZoom(fileChannel)', top, False),
        ('file uses a live source', 'scope', '_enable[0].IsChecked == true ? 0 : -1', 'FirstEnabledChannel()', top, False),
        ('refusal retains plot', 'scope', 'ScopeZoomChart.ClearAll()', 'ScopeChart.ClearAll()', 'private void RefuseFileZoom(', False),
        ('refusal hides reason', 'scope', '_zoomTraceNote = "File Zoom unavailable:', '_zoomTraceNote = "', 'private void RefuseFileZoom(', False),
        ('cursor toggle stale', 'scope', 'RefreshFileZoom()', 'UpdateStatus()', 'private void OnCursorsChanged(', False),
        ('cursor move stale', 'scope', 'RefreshFileZoom()', 'UpdateStatus()', 'private void OnChartCursorMoved(', False),
        ('channel hide stale', 'scope', 'RefreshFileZoom()', 'UpdateStatus()', 'private void OnEnableToggled(', False),
        ('mode switch stale', 'scope', 'RefreshFileZoom()', 'UpdateStatus()', 'private void OnDisplayModeChanged(', False),
        ('toggle stale', 'scope', 'if (_zoomOn) DrawZoom()', 'if (_zoomOn) UpdateStatus()', 'private void OnZoomToggle(', False),
        ('clear stale', 'scope', 'ScopeZoomChart.ClearAll()', 'ScopeChart.ClearAll()', 'private void OnClear(', False),
        ('live stale', 'scope', 'ScopeZoomChart.ClearAll()', 'ScopeChart.ClearAll()', 'private void BeginLiveView()', False),
        ('independent notice removed', 'scope', '_zoomTraceNote', '_fileTraceNote', 'private void UpdateTraceNotices()', True),
        ('core registration removed', 'registry', 'CaptureZoomRangeTests.Run', 'RemovedTests.Run', None, False),
        ('core group removed', 'tests', 'CAP-D71:', 'REMOVED:', None, True),
        ('fake group removed', 'fixture', 'CAP-D76:', 'REMOVED:', None, True),
        ('generator extraction removed', 'generator', '"%DRAW_FILE_ZOOM%": "private void DrawFileZoom("', '"%REMOVED%": "private void DrawFileZoom("', None, False),
        ('real source selector extraction removed', 'generator', '%FIRST_ENABLED%', '%REMOVED%', None, False),
        ('runner minimum removed', 'runner', 'fakeMinimum = { 0, 0, 7, 6, 5, 4, 12, 8 }',
         'fakeMinimum = { 0, 0, 0, 0, 0, 0, 0, 0 }', None, False),
        ('runner failure ignored', 'runner', 'fakeFailed == 0', 'true', None, False),
        ('Core source unlinked', 'project', 'OcsFFT.Core.csproj', 'Other.csproj', None, False),
        ('oracle independence removed', 'oracle', 'Fraction.from_float', 'float', None, True),
    ]
    killed = 0
    for label, key, old, new, signature, all_matches in cases:
        try:
            faults = check(changed(baseline, key, old, new, signature, all_matches))
            if faults:
                killed += 1
            else:
                print('SURVIVED:', label)
        except Exception as ex:
            print('INVALID:', label, repr(ex))
    # The older lazy-file static guard also owns this boundary. Exercise its
    # actual function with in-memory scope mutations so updating an old token
    # does not silently weaken the historical no-live-fallback guarantee.
    import importlib.util
    static_path = Path(__file__).resolve().parents[1] / 'static_checks.py'
    spec = importlib.util.spec_from_file_location('file_zoom_historical_static', static_path)
    historical = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(historical)
    original_read = historical.read_text
    scope_path = (Path(historical.SOLUTION) / 'src' / 'OcsFFT.App' / 'Views' / 'OscilloscopeWindow.xaml.cs').resolve()
    def historical_faults(text):
        def read(path):
            return text.encode('utf-8') if Path(path).resolve() == scope_path else original_read(path)
        historical.read_text = read
        try:
            return historical.check_lazy_file_integrity_and_owner_wiring()
        finally:
            historical.read_text = original_read
    baseline_faults = historical_faults(baseline['scope'])
    if baseline_faults:
        print('Historical guard baseline failed:', baseline_faults)
        return 1
    old_file_channel = ('int fileChannel = _enable != null && _enable.Length > 0 && _enable[0] != null\n'
                        '                    && _enable[0].IsChecked == true ? 0 : -1;')
    historical_cases = [
        ('file depends on source', old_file_channel, 'int fileChannel = FirstEnabledChannel();', top,
         'file Zoom branch'),
        ('file loses early return', 'DrawFileZoom(fileChannel);\n                return;',
         'DrawFileZoom(fileChannel);\n                UpdateStatus();', top, 'file Zoom branch'),
        ('file skips its handler', 'DrawFileZoom(fileChannel);', 'UpdateStatus();', top, 'file Zoom branch'),
        ('sparse file accepted', 'if (!_deepWindowFullRate', 'if (false', zoom, 'file Zoom must refuse'),
        ('wrong file channel accepted', 'if (ch != 0)', 'if (false)', zoom, 'file Zoom must refuse'),
        ('live ring disabled', 'else if (ring != null && ring.Count > 32)', 'else if (false)', top,
         'file Zoom must return before'),
    ]
    for label, old, new, signature, expected in historical_cases:
        try:
            mutant = changed(baseline, 'scope', old, new, signature)
            faults = historical_faults(mutant['scope'])
            if any(expected in fault for fault in faults):
                killed += 1
            else:
                print('SURVIVED HISTORICAL:', label, faults)
        except Exception as ex:
            print('INVALID HISTORICAL:', label, repr(ex))
    total = len(cases) + len(historical_cases)
    print('FILE ZOOM STATIC GUARD PROBES %s: %d/%d' %
          ('PASS' if killed == total else 'FAIL', killed, total))
    return 0 if killed == total else 1


if __name__ == '__main__':
    raise SystemExit(main())
