#!/usr/bin/env python3
"""Structural guard only: does not exercise WPF, runtime scheduling or hardware."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'


def wiring(scanner, runner, scope, feed):
    try:
        read = scanner.split('long readCursor = _cursor;', 1)[1].split('RequireUnchangedIngress();', 1)[0]
        loop = runner.split('if (diagnostics == null) step = scanner.Step();', 1)[1].split('for (int p = 0; p < sources.Length; p++)', 1)[0]
        capture = scope.split('private bool TryCaptureMultiPlanarAdvanced(', 1)[1].split('internal static string FormatPlanarTriggerDiagnostics', 1)[0]
        ui = scope.split('if ((!fast && (m.Count == 0 || IsFastMetricsReadoutActive()))', 1)[1].split('// R75: the quick-measure chip', 1)[0]
        return all((
            'out published)' in read and 'DiagnosticLastSkipped = missing;' in read,
            'readCursor >= 0 && published >= readCursor' in read,
            'finally' in loop and 'diagnostics.LastSkippedSamples = scanner.DiagnosticLastSkipped;' in loop,
            'ThreadPool.QueueUserWorkItem' in capture and 'if (first || scanFaulted)' in capture,
            'fastSnap.ConditionedWindowUnavailable' in ui and 'fastSnap.UnavailableReason' in ui,
            'rawWindow=' in feed and 'reason != _lastUnavailable[ch]' in feed,
        ))
    except IndexError:
        return False


def main():
    scanner = (CORE / 'PlanarAdvancedTriggerScanner.cs').read_text(encoding='utf-8-sig')
    runner = (CORE / 'PlanarAdvancedTriggerRunner.cs').read_text(encoding='utf-8-sig')
    scope = (APP / 'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    feed = (APP / 'PlanarFastMetricsFeed.cs').read_text(encoding='utf-8-sig')
    assert wiring(scanner, runner, scope, feed)
    assert not wiring(scanner.replace('DiagnosticLastSkipped = missing;', ''), runner, scope, feed)
    assert not wiring(scanner, runner, scope.replace('if ((!fast && (m.Count == 0 || IsFastMetricsReadoutActive()))', 'if (!fast && m.Count == 0)'), feed)
    assert not wiring(scanner, runner, scope, feed.replace('reason != _lastUnavailable[ch]', 'false'))
    print('PASS trigger diagnostics and fast-metric UI structural guards; mutation controls bite')


if __name__ == '__main__':
    main()
