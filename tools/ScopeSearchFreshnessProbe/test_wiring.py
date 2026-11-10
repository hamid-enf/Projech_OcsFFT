#!/usr/bin/env python3
"""Search-mark invalidation wiring and negative controls; static, not WPF."""
import re
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools.CaptureGapProbe.check_scope_stub import extract_method  # noqa: E402
from tools.static_checks import scan_csharp  # noqa: E402
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def check(source):
    problems = []
    def code(signature):
        return ''.join(c for _, c in scan_csharp(extract_method(source, signature)))
    try:
        # The real assignment, not a comment, must immediately follow the
        # owner retirement at every place that replaces a displayed window.
        for signature, target in (
                ('private void DisplayTriggered(', '_deepWindow[ch] = window;'),
                ('private void RedrawFrozenRecord()', '_deepWindow[ch] = slice;'),
                ('private void RedrawFrozenRecord()', '_deepWindow[ch] = tail;')):
            body = code(signature)
            if 'InvalidateSearchForNewWindow();\n' not in body or not re.search(
                    r'InvalidateSearchForNewWindow\(\);\s*' + re.escape(target), body):
                problems.append('replacement lacks owner retirement: ' + target)
        for signature, target in (
                ('private void SetFileMeasurementWindow(', '_deepWindow[ch] = null;'),
                ('private void ResetDisplayBuffers()', '_deepWindow[i] = null;'),
                ('private void OnDisplayModeChanged(', 'ScopeChart.ClearAll();')):
            body = code(signature); before = body.find('InvalidateSearchForNewWindow();'); after = body.find(target)
            if before < 0 or after < 0 or before >= after: problems.append('retirement ordering: ' + signature)
        for signature in ('private void RefuseTriggerSearch(', 'private void OnSearchClearMarks('):
            if '_searchHasDisplayedResult = false;' not in code(signature): problems.append('clear state: ' + signature)
        # R665: the mark state is set where the marks are actually DRAWN.
        # OnSearchMarkAll now validates, builds the rule and hands the
        # scan to a worker (Task.Run + the R282i generation guard,
        # because the walk reaches 5 M samples); the delivery lands in
        # ApplySearchResult, which draws the markers and owns this flag.
        # Setting it in the click handler would have claimed a displayed
        # result for a scan that had not run yet -- and a superseded scan
        # would then have left the flag true with no marks on screen.
        if '_searchHasDisplayedResult = true;' not in code('private void ApplySearchResult('): problems.append('missing result state')
        # ...and the worker's own supersession guard is part of this law:
        # a scan that lands after the window or the criteria moved must
        # not set the flag at all.
        if 'if (generation != _searchGeneration) return;' not in code('private void OnSearchMarkAll('):
            problems.append('missing supersession guard')
        for signature in ('private void InvalidateSearchForNewWindow()', 'private void InvalidateSearchForNewCriteria()'):
            if '_searchGeneration++;' not in code(signature): problems.append('in-flight scan not retired: ' + signature)
    except ValueError as e:
        problems.append('method extraction: ' + str(e))
    return problems


def main():
    source = SOURCE.read_text(encoding='utf-8-sig')
    if check(source): raise AssertionError(check(source))
    variants = (
        ('triggered', 'InvalidateSearchForNewWindow();\n                _deepWindow[ch] = window;'),
        ('frozen', 'InvalidateSearchForNewWindow();\n                    _deepWindow[ch] = slice;'),
        ('rolling', 'InvalidateSearchForNewWindow();\n                    _deepWindow[ch] = tail;'),
        ('file', 'private void SetFileMeasurementWindow(double[] view, long retainedStart)\n        {\n            InvalidateSearchForNewWindow();'),
        ('reset', 'private void ResetDisplayBuffers()\n        {\n            InvalidateSearchForNewWindow();'),
        ('mode', 'if (mode != 0) InvalidateSearchForNewWindow();'),
        ('search-set', '_searchHasDisplayedResult = true;'),
    )
    for name, anchor in variants:
        if source.count(anchor) != 1: raise AssertionError(name + ' anchor')
        if not check(source.replace(anchor, anchor.replace('InvalidateSearchForNewWindow();', '').replace('_searchHasDisplayedResult = true;', ''), 1)):
            raise AssertionError('undetected regression: ' + name)
    print('R442 SCOPE FRESHNESS WIRING: %d/%d controls passed (static only)' % (len(variants) + 1, len(variants) + 1))


if __name__ == '__main__':
    main()
