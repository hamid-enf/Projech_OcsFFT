#!/usr/bin/env python3
"""Structural guard for field logging, not a runtime or hardware test."""
from pathlib import Path
root = Path(__file__).resolve().parents[2]
def read(path): return (root / path).read_text(encoding='utf-8-sig')
app = read('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
chart = read('OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs')
core = read('OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarLiveSession.cs')
trace = read('OcsFFT_Solution/src/OcsFFT.Core/Acquisition/ScopeDataTrace.cs')
transport = read('OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs')
startup = read('OcsFFT_Solution/src/OcsFFT.App/App.xaml.cs')
def check(a, c, p, t, d, start):
    return all(x in a for x in (
        'ScopeTraceValueStage.RollingInput', 'ScopeTraceValueStage.RollingConditioned',
        'ScopeTraceValueStage.RollingAcquired', 'ScopeTraceValueStage.LegacyInput',
        'ScopeTraceValueStage.LegacyAcquired', 'ScopeTraceValueStage.TriggerRaw',
        'ScopeTraceValueStage.TriggerDecimated', 'ScopeTraceValueStage.TriggerConditioned',
        'ScopeTraceValueStage.TriggerView', 'ScopeTraceValueStage.AutoInput',
        'ScopeTraceValueStage.AutoView', 'ScopeTraceValueStage.PersistenceInput',
        'ScopeTraceValueStage.PersistenceDisplay', 'ScopeTraceValueStage.PersistencePainted',
        'ScopeTraceValueStage.XySelectedX', 'ScopeTraceValueStage.XySelectedY',
        'AttachLegacyScopeIngress(', 'DetachLegacyScopeIngress(')) and all(x in c for x in (
        'ProbeDirectPlanarFrame(trace, frame', 'ScopeTraceValueStage.DisplayPoint',
        'ScopeTraceValueStage.ChartMin', 'ScopeTraceValueStage.ChartFlags',
        'ScopeTraceValueStage.ChartBitmap', 'ScopeTraceValueStage.ChartRenderMs',
        'ScopeTraceValueStage.XyX', 'ScopeTraceValueStage.XyY')) and all(x in p for x in (
        'ProbeAcceptedFrame(grp)', 'ScopeTraceValueStage.IngressCode',
        'ScopeTraceValueStage.StoredCode', 'ScopeTraceValueStage.HardwareVolts')) and all(x in t for x in (
        'Monitor.TryEnter(_eventGate)', 'event_contended=', 'event_overwritten=',
        'probe_schema=1', 'ScopeDataTraceSite.ProbeContext')) and all(x in d for x in (
        'IScopeDataTraceIngress.AttachScopeDataTrace', 'ScopeTraceValueStage.DatagramAccepted',
        'ScopeTraceValueStage.DatagramFrameSeq', 'ScopeTraceValueStage.DecodedCode')) and (
        'ScopeDataTrace.EnabledByDefault = true;' in start)
assert check(app, chart, core, trace, transport, startup)
assert not check(app.replace('ScopeTraceValueStage.RollingInput', 'removed'), chart, core, trace, transport, startup)
assert not check(app, chart.replace('ScopeTraceValueStage.ChartBitmap', 'removed'), core, trace, transport, startup)
assert not check(app, chart, core, trace, transport.replace('ScopeTraceValueStage.DecodedCode', 'removed'), startup)
assert not check(app, chart, core, trace, transport, startup.replace('ScopeDataTrace.EnabledByDefault = true;', 'removed'))
print('PASS scope pipeline probe wiring with mutation controls (structural only)')
