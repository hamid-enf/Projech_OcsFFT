#!/usr/bin/env python3
"""Selected in-memory mutations of each GPT-F10 chart rate guard, not UI tests."""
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
    chart = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs').read_text(encoding='utf-8-sig')
    baseline = checks._chart_local_rate_guard_problems(chart)
    if baseline:
        print('Chart rate guard baseline failed:', baseline)
        return 1
    targets = (
        ('SetLineData', 'public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)'),
        ('SetPreparedStaticData', 'public void SetPreparedStaticData('),
        ('FeedStreamMirror', 'public void FeedStreamMirror(int line, double[] samples, double sampleRateHz,\n            double tSkewSeconds, long wireStartIndex)'),
        ('AppendStream', 'public void AppendStream(int line, double[] samples, double sampleRateHz, double tSkewSeconds)'),
    )
    edits = (
        ('NaN', 'double.IsNaN(sampleRateHz) || ', ''),
        ('infinity', 'double.IsInfinity(sampleRateHz) || ', ''),
        ('nonpositive', 'sampleRateHz <= 0.0', 'sampleRateHz < 0.0'),
    )
    passed = invalid = 0
    for label, signature in targets:
        body = extractor.extract_method(chart, signature)
        for desc, old, new in edits:
            if body.count(old) != 1 or chart.count(body) != 1:
                invalid += 1
                print('INVALID anchor:', label, desc)
                continue
            modified = chart.replace(body, body.replace(old, new, 1), 1)
            failures = checks._chart_local_rate_guard_problems(modified)
            if len(failures) == 1 and ('SimpleLineChart.' + label + ' ') in failures[0]:
                passed += 1
            else:
                print('MISSED:', label, desc, failures)
    total = len(targets) * len(edits)
    print('CHART RATE GUARD %s: %d/%d (%d invalid)' %
          ('PASS' if passed == total and invalid == 0 else 'FAIL', passed, total, invalid))
    return 0 if passed == total and invalid == 0 else 1


if __name__ == '__main__':
    raise SystemExit(main())
