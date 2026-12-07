#!/usr/bin/env python3
"""Check unified planar live session wiring and ordering in Scope source (not a WPF test).

This is a source-level regression guard, not proof of threading, hardware,
performance or Windows/.NET build correctness. Run from any directory.
"""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "CaptureGapProbe"))
from check_scope_stub import extract_method


def ordered(text, *tokens):
    pos = -1
    for token in tokens:
        pos = text.find(token, pos + 1)
        if pos < 0:
            raise AssertionError("missing or out-of-order token: " + token)


def main():
    source = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs").read_text(encoding="utf-8-sig")
    build = extract_method(source, "private bool TryBuildSources(out string error, bool forTriggered)")
    rollback = extract_method(source, "private void QueueFailedStartPlanarRetirement(")
    stop = extract_method(source, "private string StopRunDevice(")
    teardown = extract_method(source, "private void TeardownDevice(")
    status = extract_method(source, "private void UpdatePlanarRunWarning()")

    for retired in ("OCSFFT_PLANAR_SHADOW", "OCSFFT_PLANAR_LIVE",
                    "DeviceStreamSource", "DisposePumpBundle", "StreamPump"):
        assert retired not in build, "retired acquisition symbol present in TryBuildSources: " + retired
        assert retired not in stop, "retired acquisition symbol present in StopRunDevice: " + retired
        assert retired not in teardown, "retired acquisition symbol present in TeardownDevice: " + retired

    for required in (
        "Unified planar acquisition cannot combine independent ADC clocks",
        "new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(",
        "SampleCodeFormat.Float64",
        "SampleCodeFormat.Int16",
        "QueueFailedStartPlanarRetirement(startingPlanar)",
    ):
        assert required in build, "missing unified planar guard or rollback: " + required

    ordered(
        build,
        "startingPlanar = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(",
        "startingPlanarSources.Add(new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(",
        "board.Start(packedRawRequested);",
        "_runPlanarShadow = startingPlanar;",
        "_runPlanarLive = true;",
        "startingPlanar = null;",
        "startingPlanarSources.Clear();",
    )
    ordered(
        rollback,
        "_deviceTeardown = gate.Task;",
        "RegisterDeviceTeardown(gate.Task);",
        "Task.Run(delegate",
        "session.Dispose();",
        "drain.Wait(2000)",
        "gate.TrySetResult(true);",
    )
    assert "startingPlanar.RequestDetach()" not in build

    ordered(
        stop,
        "planarShadow = _runPlanarShadow;",
        "_runPlanarShadow = null;",
        "_runPlanarLive = false;",
        "Task.Run(delegate",
        "TeardownDevice(device, previous, stopTask, planarSources, rawArchive, planarShadow,",
    )
    assert "planarShadow.Dispose()" not in stop

    ordered(
        teardown,
        'TeardownChain.Stage("drain"',
        'TeardownChain.Stage("device"',
        "StopAndObserveTail(Enf.OcsFFT.Transport.EnfDevice.StopEosTimeoutMs, out deviceStopConfirmed)",
        'TeardownChain.Stage("planar"',
        "planarShadow.Dispose();",
        "planarDrain.Wait(2000)",
        'TeardownChain.Stage("resources"',
        "CloseRunPlanarRecorder(",
        "RetireLosslessLeg();",
    )
    ordered(
        teardown,
        'parked == "planar"',
        "WaitNoThrow(planarDrain, -1)",
        "planarDrain.IsFaulted",
        "new TaskCompletionSource<bool>().Task.Wait();",
    )
    assert "shadow.RejectedFrames" in status and "shadow.FaultCount" in status and "shadow.SampleIndexEstimated" in status
    # IsFaulted is a volatile read, not a store lock. Permit only this
    # explicitly checked property; other store calls still require review.
    store = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarAcquisitionStore.cs").read_text(encoding="utf-8-sig")
    assert "public bool IsFaulted { get { return Volatile.Read(ref _writeFault) != null; } }" in store
    assert "shadow.Store.IsFaulted" in status
    assert "shadow.Store." not in status.replace("shadow.Store.IsFaulted", ""), "UI status must not take the acquisition store lock"
    print("PASS: unified planar source wiring and teardown order (static guard only; no WPF/runtime execution)")


if __name__ == "__main__":
    main()
