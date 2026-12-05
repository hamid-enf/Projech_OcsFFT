#!/usr/bin/env python3
"""Structural guards for Aetherion's Scope-owned planar read-only surface."""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarLiveReadOnlyTap.cs"
SESSION = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarLiveSession.cs"
HUB = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs"
SCOPE = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
LAB = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/PowerLaboratoryWindow.xaml.cs"
TESTS = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/NextGenAnalogEngineTests.cs"
DOC = ROOT / "docs/AETHERION_POWER_LAB_DESIGN_2026-12-05_FA.md"


def body(text: str, start: str, end: str) -> str:
    a = text.index(start)
    b = text.index(end, a + len(start))
    return text[a:b]


def main() -> int:
    core, session, hub, scope, lab, tests, doc = [
        p.read_text(encoding="utf-8") for p in (CORE, SESSION, HUB, SCOPE, LAB, TESTS, DOC)
    ]
    checks = []

    def check(condition: bool, label: str) -> None:
        checks.append((condition, label))

    reader = body(core, "public sealed class PlanarLiveReadOnlyReader", "\n    }\n}")
    block = body(core, "public sealed class PlanarLiveReadBlock", "\n    /// <summary>\n    /// Read-only capability")
    tap = body(core, "public sealed class PlanarLiveReadOnlyTap", "\n    /// <summary>\n    /// Per-consumer")
    hub_property = body(hub, "public static PlanarLiveReadOnlyTap LivePlanarReadOnlyTap", "private static long _runId;")
    stop = body(hub, "private static bool StopCore(", "// Bound queued diagnostic work")

    check("CopySynchronizedContiguousSegmentOwned" in reader and "PlanarChannelStreamSource" not in reader,
          "reader copies from the common store cursor without touching per-channel source cursors")
    check(all(token in block for token in ("StartSampleIndex", "SampleRateHz", "SkippedSamples", "SkippedGapEvents",
                                           "Overflowed", "GapAfter", "SampleIndexEstimated", "PublishedSampleIndex")),
          "block carries aligned index, rate, estimated, gap and overflow metadata")
    check("public double[][]" not in block and "GetSample(" in block and "CopyPlaneTo(" in block,
          "block keeps its arrays private and only exposes read/copy operations")
    check("public PlanarLiveSession" not in tap and "public PlanarAcquisitionStore" not in tap
          and "CreateReader()" in tap and "Retire()" in tap,
          "tap exposes independent cursors but no session/store ownership")
    check("snapshot.PublishedG" in tap and "snapshot.Generation != _storeGeneration" in tap
          and "calibration != _calibrationTransitions" in tap,
          "new readers start at the live edge and reject changed store/calibration epochs")
    check("_tap.Retire();" in reader and "PlanarLiveReadStatus.ConfigurationChanged" in reader
          and "PlanarLiveReadStatus.Retired" in reader,
          "epoch changes and Scope retirement invalidate existing readers")
    check("PlanarLiveReadOnlyTap CreateReadOnlyTap(long runId)" in session,
          "Scope-owned session creates the restricted read capability")
    check("header.Running" in hub_property and "tap.RunId == header.RunId" in hub_property,
          "hub only publishes the tap for the matching active Scope run")
    check("AttachPlanarLiveReadOnlyTap(_runPlanarShadow, ScopeTapHub.Current)" in scope
          and scope.count("AttachPlanarLiveReadOnlyTap(_runPlanarShadow, ScopeTapHub.Current)") == 2,
          "rolling and triggered Scope runs attach their own planar session")
    check("_planarReadOnlyGate" in stop and "planar.Retire();" in stop
          and "CompareExchange(ref _header, updated, now)" in stop,
          "Scope stop retires the read capability before publishing stopped state")
    check("ScopeTapHub.LivePlanarReadOnlyTap" in lab and "CreateReader(" not in lab and "TryRead(" not in lab,
          "Aetherion reports availability but does not yet drain or calculate samples")
    check("CheckPlanarLiveReadOnlyTap();" in tests and "ConfigurationChanged" in tests
          and "SkippedGapEvents" in tests and "SampleRateHz == 2000" in tests
          and "startsAtLiveEdge" in tests,
          "synthetic self-test covers live-edge start, gap, rate and calibration-epoch behavior")
    check("not a continuity" in core and "هیچ‌یک از این metadataها اثبات پیوستگی فیزیکی" in doc,
          "API documentation does not elevate copied blocks to metrology proof")

    failed = [label for ok, label in checks if not ok]
    for ok, label in checks:
        print(("PASS" if ok else "FAIL") + " — " + label)
    print("AETHERION LIVE TAP CONTRACT: {}/{} ({} invalid)".format(
        len(checks) - len(failed), len(checks), len(failed)))
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
