#!/usr/bin/env python3
"""Structural UI wiring check only; does not exercise WPF scheduling."""
from pathlib import Path

base = Path('OcsFFT_Solution/src/OcsFFT.App/Views')
scope = (base / 'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
xaml = (base / 'OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig')


def check(s, x):
    try:
        observe = s.split('private void UpdatePlanarIngressProgress()', 1)[1].split(
            'private void OnStatusTick(', 1)[0]
        tick = s.split('private void OnStatusTick(', 1)[1].split(
            'private void OnFooterStatusToggled(', 1)[0]
        gate = s.split('if (IsPlanarIngressReadoutStalled())\n                {', 1)[1].split(
            'RunningMeasurements m = _measurements[ch];', 1)[0]
        policy = s.split('private bool IsPlanarIngressReadoutStalled()', 1)[1].split('private void UpdatePlanarIngressProgress()', 1)[0]
        stop = s.split('private string StopRunDevice()', 1)[1].split('_runDevice = null;', 1)[0]
        reset = s.split('private void ResetFastMetricSnapshots()', 1)[1].split('}', 1)[0]
        return all((
            'session.IngestedFrames' in observe and 'session.Store.SampleRateHz' in observe,
            '_running && _runPlanarLive && _runDevice != null' in observe,
            'Environment.TickCount64' in observe,
            'PlanarIngressStallWarning.Visibility' in observe,
            'Planar ingress resumed' in observe and 'continuity is not implied' in observe,
            tick.index('UpdatePlanarIngressProgress();') < tick.index('if (FooterStatusCheck'),
            '_cells[metric, ch].Text = "\\u2014";' in gate and 'continue;' in gate,
            '_stoppedAfterPlanarIngressStall' in policy,
            '_stoppedAfterPlanarIngressStall = _planarIngressStalled;' in stop,
            '_stoppedAfterPlanarIngressStall = false;' in reset,
            'x:Name="PlanarIngressStallWarning"' in x,
        ))
    except (ValueError, IndexError):
        return False


assert check(scope, xaml)
assert not check(scope.replace('UpdatePlanarIngressProgress();', ''), xaml)
assert not check(scope.replace('session.IngestedFrames', '0'), xaml)
assert not check(scope, xaml.replace('x:Name="PlanarIngressStallWarning"', ''))
print('PASS planar ingress-stall UI structural guards; mutation controls bite')
