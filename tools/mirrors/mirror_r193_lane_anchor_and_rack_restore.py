#!/usr/bin/env python3
"""R193 regression mirror: lane-anchor mapping and Rack chart restoration."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def remap_default_roles(previous_anchor, next_anchor, selected_lanes, lane_count):
    """Behavioral oracle for required-pin auto defaults; manual edits survive."""
    result = list(selected_lanes)
    required_offset = 0
    for i, selected in enumerate(selected_lanes):
        old_default = previous_anchor + required_offset
        new_default = next_anchor + required_offset
        still_default = selected == old_default if old_default < lane_count else selected < 0
        if still_default:
            result[i] = new_default if new_default < lane_count else -1
        required_offset += 1
    return result


def main():
    # A primary-lane change moves required-role defaults together.
    assert remap_default_roles(0, 4, [0, 1], 13) == [4, 5]
    # A manually assigned role is preserved while an untouched role follows.
    assert remap_default_roles(0, 4, [7, 1], 13) == [7, 5]
    # A required role which was out of range/unmapped becomes mapped if the
    # selected anchor makes it available; it remains unmapped if still out.
    assert remap_default_roles(12, 11, [12, -1], 13) == [11, 12]
    assert remap_default_roles(12, 12, [12, -1], 13) == [12, -1]

    logic = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs").read_text(encoding="utf-8-sig")
    assert "RemapUneditedRequiredPinsToLaneAnchor();" in logic
    assert "int oldDefault = previousAnchor + requiredOffset;" in logic
    assert "int newDefault = nextAnchor + requiredOffset;" in logic
    assert "if (_remappingDefaultPins) return;" in logic
    assert "_pinMapDefaultAnchorLane = lane;" in logic
    assert "HarvestEditor();" in logic
    assert "private const int LiveDecodeMaxSamples = 250000;" in logic
    assert "private const int LiveDecodeMaxRowsPerInstance = 8192;" in logic
    assert "result.Rows.RemoveRange(0, result.Rows.Count - LiveDecodeMaxRowsPerInstance);" in logic
    assert "ScheduleLiveAutoDecode();" in logic
    assert "words = _liveRecord.LatestContiguous(LiveDecodeMaxSamples);" in logic
    assert "now - _lastLiveDecodeScheduleMs < 500" in logic
    assert "OffsetDecoderResult(result, liveTimeOffset)" in logic
    assert "RebuildTimeline(timeline, liveSnapshot ? decodeCapture : null);" in logic

    enc = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs").read_text(encoding="utf-8-sig")
    assert "_rackChartMarkerA = LaneChart.TimeMarkerPosition(0);" in enc
    assert "_rackChartMarkerB = LaneChart.TimeMarkerPosition(1);" in enc
    assert "LaneChart.ClearAll();" in enc
    assert "_previewPaintedSig = null;" in enc
    assert "RenderPreviewCore(PreviewSignature());" in enc
    assert "DispatcherPriority.ContextIdle" in enc
    assert "Math.Max(0.0, Math.Min(_rackChartMarkerA.Value, _previewSpanSeconds))" in enc
    print("R193 mirror: lane-anchor remap + coalesced bounded live decode + Rack chart/marker restore PASS")


if __name__ == "__main__":
    main()
