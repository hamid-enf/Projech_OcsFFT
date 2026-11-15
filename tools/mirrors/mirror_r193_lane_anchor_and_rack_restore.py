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


def band_hover(bands, lane, seconds):
    selected = sorted((b for b in bands if b[0] == lane), key=lambda b: (b[1], b[2]))
    prefix_max = []
    end = float("-inf")
    for band in selected:
        end = max(end, band[2])
        prefix_max.append(end)
    lo, hi = 0, len(selected)
    while lo < hi:
        mid = lo + ((hi - lo) >> 1)
        if selected[mid][1] <= seconds:
            lo = mid + 1
        else:
            hi = mid
    labels = []
    for i in range(lo - 1, -1, -1):
        if prefix_max[i] < seconds:
            break
        if selected[i][2] >= seconds and selected[i][3]:
            labels.append(selected[i][3])
            if len(labels) == 3:
                break
    labels.reverse()
    return labels


def main():
    # A primary-lane change moves required-role defaults together.
    assert remap_default_roles(0, 4, [0, 1], 13) == [4, 5]
    # A manually assigned role is preserved while an untouched role follows.
    assert remap_default_roles(0, 4, [7, 1], 13) == [7, 5]
    # A required role which was out of range/unmapped becomes mapped if the
    # selected anchor makes it available; it remains unmapped if still out.
    assert remap_default_roles(12, 11, [12, -1], 13) == [11, 12]
    assert remap_default_roles(12, 12, [12, -1], 13) == [12, -1]

    decoded_bands = [
        (2, 0.0, 0.5, "START"),
        (2, 1.0, 2.0, "0x41 'A'"),
        (2, 1.2, 2.2, "0x42 'B'"),
        (2, 5.0, 6.0, "0x43 'C'"),
    ]
    assert band_hover(decoded_bands, 2, 1.5) == ["0x41 'A'", "0x42 'B'"]
    assert band_hover(decoded_bands, 2, 3.0) == []
    assert band_hover(decoded_bands, 3, 1.5) == []

    logic = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs").read_text(encoding="utf-8-sig")
    assert "RemapUneditedRequiredPinsToLaneAnchor();" in logic
    assert "int oldDefault = previousAnchor + requiredOffset;" in logic
    assert "int newDefault = nextAnchor + requiredOffset;" in logic
    assert "if (_remappingDefaultPins) return;" in logic
    assert "_pinMapDefaultAnchorLane = lane;" in logic
    assert "HarvestEditor();" in logic
    # R698 re-pinned the seven assertions below. Each named a surface a
    # later round deliberately removed, and because this mirror is not
    # wired into the battery nothing ever said so -- it just kept
    # asserting the shape of the code on the day it was written.
    #
    # R603/R641: the hard 250 000-sample live decode cap became a span
    # menu (250 k / 1 M / 8 M / 64 M / whole record), which is the fix for
    # C40 -- the Logic Analyzer was decoding only the newest 250 000
    # samples of a record holding up to 26.9 billion. tools/verify_checkout.py
    # pins the old call as MUST-BE-ABSENT, so the pre-R698 text of this
    # mirror and that check demanded opposite things of the same line.
    assert "private long LiveDecodeSpanSamples()" in logic
    assert "long wantSpan = LiveDecodeSpanSamples();" in logic
    assert "private const int LiveDecodeMaxRowsPerInstance = 8192;" in logic
    # Decoders can emit lanes out of order; the shared cap must sort first,
    # then trim all three result collections by time, not insertion order.
    assert "DecoderDisplayOrder.SortChronologically(result);" in logic
    assert "DecoderDisplayOrder.KeepLatest(result, LiveDecodeMaxRowsPerInstance)" in logic
    order = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/DecoderDisplayOrder.cs").read_text(encoding="utf-8-sig")
    assert "Trim(result.Rows, count)" in order
    assert "Trim(result.Annotations, count)" in order
    assert "Trim(result.BitAnnotations, count)" in order
    assert "list.RemoveRange(0, list.Count - count);" in order
    assert "ScheduleLiveAutoDecode();" in logic
    # R603 also split the gap-context read into Plan + Copy so the large
    # allocation happens outside the record lock.
    assert "PlanLatestContiguousWithGapContext(" in logic
    assert "CopyLatestContiguousWithGapContext(" in logic
    assert "LogicFilter.Apply(words, ChannelCatalog.DigitalInputCount," in logic
    assert "SegmentStarts = liveSeams" in logic
    assert "now - _lastLiveDecodeScheduleMs < 500" in logic
    assert "OffsetDecoderResult(result, liveTimeOffset)" in logic
    assert "RebuildTimeline(timeline, liveSnapshot ? decodeCapture : null);" in logic
    assert "snapshotRate = _liveRate;" in logic
    assert "new LogicCapture(shown, snapshotRate, lanes)" in logic
    # The offset now folds the ring's absolute base, so it stays correct
    # once the ring has wrapped rather than only before the first drop.
    assert ("liveTimeOffset = Math.Max(0.0, absoluteBase + heldCount - wordCount) "
            "/ snapshotRate;") in logic
    assert "new LogicCapture(words, _liveRate, lanes)" not in logic
    # The rate is now taken from the capture's reported ActualRateHz with
    # the requested rate as the fallback, instead of a bare guard.
    assert logic.count("int actualRate = captured.ActualRateHz > 0 "
                       "? captured.ActualRateHz : rate;") == 2
    assert "rate = _liveRate;" in logic
    assert "_liveRecord.PlanLatestContiguous(wantedTail);" in logic

    enc = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs").read_text(encoding="utf-8-sig")
    chart = (ROOT / "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs").read_text(encoding="utf-8-sig")
    xaml = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml").read_text(encoding="utf-8-sig")
    main = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs").read_text(encoding="utf-8-sig")
    assert 'SelectionChanged="OnLaneDockSelectionChanged"' in xaml
    assert "ProtocolEncoderHost.IsVisibleChanged += OnEncoderHostVisibilityChanged;" in enc
    assert "ProcessLaneDockSelection(LaneDock.SelectedIndex);" in enc
    assert "ProtocolEncoderHost.IsVisibleChanged -= OnEncoderHostVisibilityChanged;" in main
    assert "LaneDock.SelectionChanged += OnLaneDockSelectionChanged;" not in enc
    assert "private void HandleLaneDockSelectionChanged(" in enc
    assert "private void OnLaneDockSelectionChanged(" in main
    assert "e.AddedItems[i] is TabItem" in enc and "e.RemovedItems[i] is TabItem" in enc
    # R677 (88d7ed2) moved the Digital Output chart onto our own engine,
    # so both tags are NativeDigitalLaneChart now. The property this pair
    # guards is the independent lifecycle of the two charts, not the type
    # name they happened to have in R193.
    assert '<charting:NativeDigitalLaneChart x:Name="LaneChart" />' in xaml
    assert ('<charting:NativeDigitalLaneChart x:Name="EncoderChart" '
            'Visibility="Collapsed" />') in xaml
    assert 'x:Name="LaneZoomBar"' in xaml and 'x:Name="EncoderZoomBar"' in xaml
    import re
    lane_chart_calls = re.findall(r"\bLaneChart\.(\w+)", enc)
    assert set(lane_chart_calls) == {"Visibility"}, lane_chart_calls
    assert "LaneChart.ClearAll" not in enc and "LaneChart.ShowCapture" not in enc
    assert "_previewSpanSeconds = spanSec;" not in enc
    mode = enc[enc.index("private void ProcessLaneDockSelection(") : enc.index("private void ResetEncodersFor(")]
    assert "LaneChart.Visibility = Visibility.Collapsed;" in mode
    assert "EncoderChart.Visibility = Visibility.Visible;" in mode
    assert "EncoderChart.Visibility = Visibility.Collapsed;" in mode
    assert "LaneChart.Visibility = Visibility.Visible;" in mode
    assert "SaveRackChartStateBeforeEncoder" not in enc
    assert "RestoreRackChartAfterEncoder" not in enc
    paint = enc[enc.index("private void PaintEncoderPlanOnPreview(") : enc.index("private static string FormatDurationEngineering(")]
    assert "EncoderChart." in paint and "LaneChart" not in paint
    assert "EncoderChart.ShowCapture(chartWords, sampleRate);" in paint
    # Separate charts no longer need the unused HasCaptureData property.
    assert "RebuildDecoderBandIndex(bands);" in chart
    assert "PrefixMaxEnd" in chart and "DecoderTextAt(lane, xSec)" in chart
    assert "Decode: " in chart and "scanned > 64" in chart
    assert "labels.Count == 3" in chart and "TextWrapping = TextWrapping.Wrap" in chart
    assert "DispatcherPriority.ContextIdle" not in enc
    assert "_rackChart" not in enc
    print("R193 mirror: lane-anchor remap + coalesced live decode + independent Rack/Encoder chart lifecycle PASS")


if __name__ == "__main__":
    main()
