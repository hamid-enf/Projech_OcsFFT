#!/usr/bin/env python3
"""Selected in-memory mutations of native chart rate guards, not UI tests."""
import importlib.util
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('static_checks_chart', ROOT / 'tools/static_checks.py')
checks = importlib.util.module_from_spec(spec)
spec.loader.exec_module(checks)
spec = importlib.util.spec_from_file_location('chart_extract', ROOT / 'tools/CaptureGapProbe/check_scope_stub.py')
extractor = importlib.util.module_from_spec(spec)
spec.loader.exec_module(extractor)


def main():
    targets = (
        ('NativeFftChart', 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeFftChart.cs',
         'SetLineData', 'public void SetLineData(int line, double[] samples, double sampleRateHz, double x0, int maxPoints)'),
        ('NativeFftChart', 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeFftChart.cs',
         'SetPreparedStaticData', 'public void SetPreparedStaticData('),
        ('NativeScopeChart', 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs',
         'SetLineData', 'public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)'),
        ('NativeScopeChart', 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs',
         'FeedStreamMirrorWithGroupCentre', 'public void FeedStreamMirrorWithGroupCentre(int line, double[] samples, double sampleRateHz,\n            double tSkewSeconds, long wireStartIndex, double groupCentreSeconds)'),
    )
    edits = (
        ('NaN', 'double.IsNaN(sampleRateHz) || ', ''),
        ('infinity', 'double.IsInfinity(sampleRateHz) || ', ''),
        ('nonpositive', 'sampleRateHz <= 0.0', 'sampleRateHz < 0.0'),
    )
    passed = invalid = 0
    sources = {}
    for component, relative_path, label, signature in targets:
        chart = sources.get(relative_path)
        if chart is None:
            chart = (ROOT / relative_path).read_text(encoding='utf-8-sig')
            sources[relative_path] = chart
        selected = ((label, signature),)
        baseline = checks._chart_local_rate_guard_problems(chart, component, selected)
        if baseline:
            print('Rate guard baseline failed:', baseline)
            return 1
        body = extractor.extract_method(chart, signature)
        for desc, old, new in edits:
            if body.count(old) != 1 or chart.count(body) != 1:
                invalid += 1
                print('INVALID anchor:', component, label, desc)
                continue
            modified = chart.replace(body, body.replace(old, new, 1), 1)
            failures = checks._chart_local_rate_guard_problems(modified, component, selected)
            if len(failures) == 1 and (component + '.' + label + ' ') in failures[0]:
                passed += 1
            else:
                print('MISSED:', component, label, desc, failures)

    scope_path = 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs'
    scope = sources[scope_path]
    forwarding = (
        ('AppendStream', 'public void AppendStream(int line, double[] samples, double sampleRateHz, double tSkewSeconds)',
         'FeedStreamMirror(line, samples, sampleRateHz, tSkewSeconds);'),
        ('FeedStreamMirror', 'public void FeedStreamMirror(int line, double[] samples, double sampleRateHz,\n            double tSkewSeconds, long wireStartIndex)',
         'FeedStreamMirrorWithGroupCentre(line, samples, sampleRateHz, tSkewSeconds, wireStartIndex, 0.0);'),
    )
    for label, signature, delegation in forwarding:
        body = extractor.extract_method(scope, signature)
        if delegation in body:
            passed += 1
        else:
            print('MISSED delegation:', label, delegation)

    total = len(targets) * len(edits) + len(forwarding)
    print('NATIVE CHART RATE GUARD %s: %d/%d (%d invalid)' %
          ('PASS' if passed == total and invalid == 0 else 'FAIL', passed, total, invalid))
    return 0 if passed == total and invalid == 0 else 1


if __name__ == '__main__':
    raise SystemExit(main())
