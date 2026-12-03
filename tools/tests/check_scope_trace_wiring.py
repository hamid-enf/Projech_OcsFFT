#!/usr/bin/env python3
"""Structural guard only: not a substitute for WPF/board execution."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def check(core, app, transport):
    session = core.split("public sealed class PlanarLiveSession", 1)[-1]
    return all((
        'TryCreateFromEnvironment(_device as IScopeDataTraceSource)' in session,
        'ScopeDataTraceSite.FrameAccepted' in session,
        'ScopeDataTraceSite.RejectOrder' in session,
        'ScopeDataTraceSite.GapObserved' in session,
        'ScopeDataTraceSite.MeasurePlane0 + planeIndex' in session,
        'if (_trace != null) _trace.Dispose();' in session,
        'ScopeTraceSite.LegacyChunk' in app,
        'ScopeTraceSite.LegacySeam' in app,
        'ScopeTraceSite.LegacyPlane0 + ch' in app,
        'ScopeTraceSite.EdgeCandidate' in app,
        'ScopeTraceSite.DisplayApplied' in app,
        'ScopeTraceSite.RollingProcessed' in app,
        'ScopeTraceSite.BuildRawPoints + route - 1' in app,
        'ScopeTraceSite.DisplayMathUnavailable' in app,
        'if (!mathApplied) ScopeChart.ClearLine(5);' in app,
        'Clear the rendered line as well as the planar' in app,
        'ScopeTraceSite.TriggerRun' in app,
        'ScopeTraceSite.TriggerFallbackPath' in app,
        'ScopeTraceSite.TriggerOutcome' in app,
        'if (ownsTriggerTrace) triggerTrace.Dispose();' in app,
        'owner=" + (tapContext.OwnsTrace ? "legacy_worker" : "planar_session")' in app,
        'if (tapContext.OwnsTrace) tapContext.Trace.Dispose();' in app,
        'NotePlanarDirectBlock(session, ' in app,
        'if (!Monitor.TryEnter(_gate))' in transport,
        'ScopeDataTraceSite.DeviceGateBusy' in transport,
        'ScopeDataTraceSite.DeviceParserGaps' in transport,
    ))


def main():
    core = read('OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarLiveSession.cs')
    app = read('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
    transport = read('OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs')
    assert check(core, app, transport)
    assert not check(core.replace('ScopeDataTraceSite.RejectOrder', 'removed'), app, transport)
    assert not check(core, app.replace('ScopeTraceSite.LegacySeam', 'removed'), transport)
    assert not check(core, app.replace('ScopeTraceSite.TriggerFallbackPath', 'removed'), transport)
    assert not check(core, app, transport.replace('if (!Monitor.TryEnter(_gate))', 'removed'))
    print('PASS scope trace structural wiring; mutation controls bite (not a runtime test)')


if __name__ == '__main__':
    main()
