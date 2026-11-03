#!/usr/bin/env python3
"""Prove the R218 XY/scroll guard follows the real Signal Lab partial.

All mutations are in-memory overlays. This is a structural guard test, not a
Windows/WPF rendering, SciChart, acquisition or device test.
"""
import importlib.util
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CHART = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views'
spec = importlib.util.spec_from_file_location('xy_static_checks', ROOT / 'tools/static_checks.py')
sc = importlib.util.module_from_spec(spec)
sys.dont_write_bytecode = True
spec.loader.exec_module(sc)

LAB = APP / 'SignalLabWindow.xaml.cs'
RECIPE = APP / 'SignalLabWindow.RecipePreview.cs'
XAML = APP / 'SignalLabWindow.xaml'
XY = CHART / 'XyTraceChart.xaml.cs'
original_read = sc.read_text


def check_overlay(path=None, old=None, new=None, extra='', occurrences=1):
    overlay = {}
    if path is not None:
        raw = path.read_bytes()
        bom = b'\xef\xbb\xbf' if raw.startswith(b'\xef\xbb\xbf') else b''
        text = raw.decode('utf-8-sig')
        if text.count(old) != occurrences:
            raise ValueError('Unexpected mutation anchor count: ' + str(path) + ' ' + old)
        overlay[str(path.resolve())] = bom + (text.replace(old, new) + extra).encode('utf-8')
    def read_overlay(candidate):
        key = str(Path(candidate).resolve())
        return overlay[key] if key in overlay else original_read(candidate)
    sc.read_text = read_overlay
    try:
        return sc.check_xy_view_and_chart_scroll_wiring()
    finally:
        sc.read_text = original_read


def main():
    baseline = check_overlay()
    if baseline:
        print('BASELINE FAIL:', baseline)
        return 1
    trace = 'XyChart.SetTrace(both[0], both[1]'
    wrapper = 'RenderRecipePreview(sender, e);'
    cases = [
        (RECIPE, trace, 'XyChart.Disconnected(both[0], both[1]', '', 'XY wiring'),
        (RECIPE, trace, 'XyChart.Disconnected(both[0], both[1]',
         '\n// ' + trace + '\n', 'XY wiring'),
        (RECIPE, trace, 'XyChart.Disconnected(both[0], both[1]',
         '\nprivate void Unrelated() { ' + trace + '); }\n', 'XY wiring'),
        (LAB, wrapper, 'DisconnectedPreview(sender, e);', '', 'XY wiring'),
        (LAB, wrapper, 'DisconnectedPreview(sender, e); // ' + wrapper, '', 'XY wiring'),
        (LAB, 'VdivCombo.IsEnabled = !xy', 'VdivCombo.IsEnabled = true', '', 'XY wiring'),
        (LAB, 'private bool EnsureXyUsable', 'private bool DisconnectedXyFallback', '', 'XY wiring'),
        (LAB, 'XyChart.AppendTrail(both[0], both[1])', 'XyChart.DisconnectedTrail(both[0], both[1])', '', 'XY wiring'),
        (LAB, 'XyChart.BeginTrail(20000)', 'XyChart.DisconnectedBegin(20000)', '', 'XY wiring', 2),
        # Clear chart and the unmatched retained-XY branch must each clear;
        # mutating both at once would let either missing call hide behind the other.
        (LAB, 'PreviewChart.ClearMarkers();\n            XyChart.ClearTrace()',
         'PreviewChart.ClearMarkers();\n            XyChart.DisconnectedClear()', '', 'XY wiring'),
        (LAB, 'if (_previewShows == "played")\n                {\n                    XyChart.ClearTrace()',
         'if (_previewShows == "played")\n                {\n                    XyChart.DisconnectedClear()', '', 'XY wiring'),
        (XAML, 'x:Name="XyChart"', 'x:Name="MissingXyChart"', '', 'lab needs the XY chart'),
        (XY, 'AcceptsUnsortedData = true', 'AcceptsUnsortedData = false', '', 'AcceptsUnsortedData', 2),
    ]
    passed = 1
    for case in cases:
        path, old, new, extra, expected = case[:5]
        occurrences = case[5] if len(case) > 5 else 1
        issues = check_overlay(path, old, new, extra, occurrences)
        if not any(expected in issue for issue in issues):
            print('MUTANT ESCAPED:', path.name, old, issues)
            return 1
        passed += 1
    print('R282.431 XY PARTIAL GUARD: {}/{} passed (baseline + overlays).'.format(passed, len(cases) + 1))
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, ValueError) as exc:
        print('XY PARTIAL GUARD FAIL:', exc)
        sys.exit(1)
