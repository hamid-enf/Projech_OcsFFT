#!/usr/bin/env python3
"""Check opt-in shadow wiring and ordering in Scope source (not a WPF test).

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
    stop = extract_method(source, "private string StopRunDevice()")
    teardown = extract_method(source, "private void TeardownDevice(")
    status = extract_method(source, "private void UpdatePlanarRunWarning()")
    for required in ("OCSFFT_PLANAR_SHADOW", '"1"', "forTriggered || board.TransferMode",
                     "_decimFactor != 1 || _expertIndependentAdcTimers", "SampleCodeFormat.Int8",
                     "SampleCodeFormat.Int16", "QueueFailedStartPlanarRetirement(startingPlanar)"):
        assert required in build, "missing opt-in guard or rollback: " + required
    ordered(build, "startingPlanar = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(",
            "DeviceStreamSource.DefaultCapacity, livePlanar ? startingPlanar : null", "board.Start(packedRawRequested);", "_runPlanarShadow = startingPlanar;",
            "startingPlanar = null;", "startingTaps.Clear();")
    ordered(rollback, "_deviceTeardown = gate.Task;", "RegisterDeviceTeardown(gate.Task);",
            "Task.Run(delegate", "session.Dispose();", "drain.Wait(2000)", "gate.TrySetResult(true);")
    assert "OCSFFT_PLANAR_LIVE" in build and "_expertIndependentAdcTimers && boardChannels.Count > 1" in build
    assert "startingPlanar.RequestDetach()" not in build
    ordered(stop, "planarShadow = _runPlanarShadow;", "_runPlanarShadow = null;",
            "Task.Run(delegate", "TeardownDevice(device, previous, stopTask, pump, stages, taps, rawArchive, recorder, planarShadow,")
    assert "planarShadow.Dispose()" not in stop
    ordered(teardown, 'TeardownChain.Stage("device"', "StopAndObserveTail(1500, out deviceStopConfirmed)",
            'TeardownChain.Stage("planar"', "planarShadow.Dispose();", "planarDrain.Wait(2000)",
            'TeardownChain.Stage("resources"', "DisposePumpBundle(pump, stages);")
    assert "shadow.RejectedFrames" in status and "shadow.FaultCount" in status and "shadow.SampleIndexEstimated" in status
    assert "shadow.Store." not in status, "UI status must not take the acquisition store lock"
    ordered(teardown, 'parked == "planar"', 'WaitNoThrow(planarDrain, -1)',
            'planarDrain.IsFaulted', 'new TaskCompletionSource<bool>().Task.Wait();')
    print("PASS: opt-in shadow source wiring and teardown order (static guard only; no WPF/runtime execution)")


if __name__ == "__main__":
    main()
