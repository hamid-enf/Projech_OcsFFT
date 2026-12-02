#!/usr/bin/env python3
"""Structural App wiring checks; not a substitute for WPF integration tests."""
from pathlib import Path

root = Path('OcsFFT_Solution/src/OcsFFT.App/Views')
scope = (root / 'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
feed = (root / 'PlanarFastMetricsFeed.cs').read_text(encoding='utf-8-sig')
logger = (root / 'OscilloscopeWindow.ScopeLogger.cs').read_text(encoding='utf-8-sig')
phase = (root / 'OscilloscopeWindow.QuickPhase.cs').read_text(encoding='utf-8-sig')

def check(scope, feed, logger, phase):
    try:
        snapshot = scope.split('private bool TryGetFastMetricSnapshot(', 1)[1].split('private void ResetFastMetricSnapshots()', 1)[0]
        export = scope.split('private SessionDocument BuildSessionDocument(', 1)[1].split('RunningMeasurements m = _measurements[ch];', 1)[0]
        assistant = scope.split('action.Kind == Enf.OcsFFT.Core.Assistant.IntentKind.Measure', 1)[1].split('if (ConfigHint != null)\n                        ConfigHint.Text = "Lab Assistant applied:', 1)[0]
        scpi = scope.split('public ScpiMeasurement Measure(int channel)', 1)[1].split('RunningMeasurements m =', 1)[0]
        return all((
            ').ForCompleteWindow();' in feed,
            snapshot.count('snap = snap.ForCompleteWindow();') == 2,
            'fastSnap.ConditionedWindowUnavailable || double.IsNaN(fastSnap.Vpp)' in export,
            'if (IsFastMetricsReadoutOwned()) continue;' in export,
            'if (IsFastMetricsReadoutOwned()) continue;' in logger,
            'if (IsFastMetricsReadoutOwned())' in assistant,
            'phaseA.ConditionedWindowUnavailable' in phase and 'phaseB.ConditionedWindowUnavailable' in phase,
            '_acquireMode == AcquireMode.Envelope' in phase,
            'no verified planar pair' in phase,
            'if (IsPlanarIngressReadoutStalled()) continue;' in export,
            'if (_owner.IsPlanarIngressReadoutStalled())' in scpi and 'Count = 0, Mean = double.NaN' in scpi,
            'if (IsPlanarIngressReadoutStalled()) return;' in logger,
            'if (IsPlanarIngressReadoutStalled())' in assistant,
            'if (IsPlanarIngressReadoutStalled())' in phase,
            'meas.Append("stale-ingress")' in scope and 'IsPlanarIngressReadoutStalled() ? "stale-ingress"' in scope,
        ))
    except (ValueError, IndexError):
        return False

assert check(scope, feed, logger, phase)
assert not check(scope, feed.replace(').ForCompleteWindow();', ');'), logger, phase)
assert not check(scope, feed, logger.replace('if (IsFastMetricsReadoutOwned()) continue;', ''), phase)
assert not check(scope, feed, logger, phase.replace('phaseA.ConditionedWindowUnavailable', 'false'))
assert not check(scope, feed, logger.replace('if (IsPlanarIngressReadoutStalled()) return;', ''), phase)
assert not check(scope.replace('if (_owner.IsPlanarIngressReadoutStalled())', ''), feed, logger, phase)
print('PASS planar App measurement policy structural guards; mutation controls bite')
