#!/usr/bin/env python3
"""R193 mirrors: opt-in LA overlays, SPI sample adequacy, live telemetry, chart layout."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def samples_per_clock(periods):
    if len(periods) < 4:
        return 0
    ordered = sorted(periods[:4096])
    return ordered[(len(ordered) - 1) // 4]


def track_rows(track_ids):
    slots = {track: slot for slot, track in enumerate(sorted(set(track_ids)))}
    return slots, len(slots)


def average_rate(periods, sample_rate):
    return sample_rate * len(periods) / sum(periods)


def main():
    assert samples_per_clock([4] * 12) == 4
    assert samples_per_clock([8] * 12) == 8
    assert samples_per_clock([5, 5, 5, 5, 16, 16, 16, 16]) == 5
    one, n1 = track_rows([0, 0, 0])
    two, n2 = track_rows([0, 1, 0, 1])
    assert n1 == 1 and one[0] == 0
    assert n2 == 2 and two[0] == 0 and two[1] == 1
    # At 10 MS/s a 600 kHz period is 16.667 samples: a one-cycle readout
    # alternates between 625 kHz and 588.235 kHz, while three-cycle average
    # recovers 600 kHz (the exact symptom reported on the bench).
    periods = [16, 17, 17]
    assert 10_000_000 / periods[0] == 625_000
    assert abs(10_000_000 / periods[1] - 588_235.294) < 0.01
    assert average_rate(periods, 10_000_000) == 600_000

    xaml = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml").read_text(encoding="utf-8-sig")
    ui = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs").read_text(encoding="utf-8-sig")
    live = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveRecord.cs").read_text(encoding="utf-8-sig")
    spi = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/SpiDecoder.cs").read_text(encoding="utf-8-sig")
    chart = (ROOT / "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs").read_text(encoding="utf-8-sig")
    measurements = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/LaneMeasurements.cs").read_text(encoding="utf-8-sig")
    tests = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")
    uart_bytes = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/UartBytes.cs").read_text(encoding="utf-8-sig")
    i2c_bytes = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/I2cBytes.cs").read_text(encoding="utf-8-sig")

    for name in ("NavigatorCheck", "TimelineCheck"):
        line = next(line for line in xaml.splitlines() if f'x:Name="{name}"' in line)
        assert "IsChecked=\"True\"" not in line
    assert "MarkerCheck.IsChecked = true" not in ui
    assert "OnToggleDecks(null, new RoutedEventArgs())" in ui

    assert "TotalAppendedSamples" in live and "_totalAppended += count" in live
    for token in (" request ", " / timer ", "host RX", "LatestContiguous(4096)", "stream drops", "ring evicted", "enabled lanes identical"):
        assert token in ui, token
    assert "samplesPerClock < 8.0" in spi and "8 or more are recommended" in spi
    assert "MaxBitCellAnnotationsPerLane" in spi and "result.BitAnnotations.Add" in spi
    assert "R193: SPI sample-quality warning" in tests
    assert "R194: 250 kHz SPI decodes identically at 1 MS/s and 2 MS/s" in tests
    assert "SPI bit-cell bands carry bit index/value" in tests
    assert "halfPeriodSamples = 5" in tests
    assert "annotation.Track" in ui and "result.BitAnnotations" in ui

    # R698: ": new DoubleCollection { 3.0, 2.0 }" used to appear here. R669
    # (e470c99) hoisted those per-line allocations into shared FROZEN
    # DoubleCollections and this mirror was never updated, so it had been
    # dying on its first chart assertion ever since -- unnoticed, because
    # it is not wired into the battery. Pinning the literal would now mean
    # demanding the allocation back; pin the shared instance instead, which
    # is both the current behaviour and the property R669 bought.
    for token in ("TryMeasureAverageCycles", "f avg ", "avg span bin ~", "public readonly int Track", "_decoderTrackSlots", "DrawDecoderBoundaries",
                  "DecoderBoundaryDash = MakeFrozenDash(3.0, 2.0)", "dash.Freeze();", "labelMinPx", "rowPixels >= 11.0"):
        assert token in chart, token
    # The old token-only check passed even when the UI inverted the TOTAL
    # multi-cycle duration. Pin the shared implementation wiring too; this
    # remains a static check, not a WPF execution test.
    assert "LaneMeasurements.AverageCyclePeriodSeconds(avgCycles" in chart
    assert "return (totalSamples / cycles) / sampleRateHz;" in measurements
    assert "LogicFilter.SegmentBoundsAt(totalN, i, seams" in chart
    assert "isError, bandTrack * 2 + Math.Min(1, annotation.Track)" in ui
    assert "bandTrack * 2 + 1" in ui
    assert "DecoderBitGridCheck" in ui and "DecoderBitValuesCheck" in ui
    assert "DecoderWordSpansCheck" in ui and "SetDecoderGuideOptions" in chart
    for token in ("DecoderWordSpansCheck", "DecoderBitGridCheck", "DecoderBitValuesCheck"):
        assert token in xaml, token
    assert "IsBitCell" in chart and "_decoderShowBitGrid" in chart
    assert "Replace all inline decoder bands" in chart
    assert "AddBitAnnotations" in uart_bytes and '"b" + bit.ToString(CultureInfo.InvariantCulture)' in uart_bytes
    assert "AddBitAnnotations" in i2c_bytes and "risingEdges[bit + 1]" in i2c_bytes
    # R698 re-pinned the next three. All three named surfaces were removed
    # by rounds this mirror predates, so it had been failing on them
    # unnoticed -- it is not wired into the battery, and it dies at its
    # first bad assert, so the FIRST stale token (the dash literal, R669)
    # hid these three behind it.
    #
    # R646 (59d2a10) deleted the warning this used to look for, and was
    # right to. What stood there was a hand-maintained list of seven
    # "verified" decoders while eleven walked their segments, plus a
    # sentence telling the user a row "may combine samples across a gap"
    # before drawing it anyway. A row spanning a seam is not doubtful, it
    # is a claim about two instants that were never adjacent on the wire.
    # Demanding that sentence back would be demanding the weaker surface,
    # so pin the universal filter that replaced it.
    assert "SeamSafeRows.EnforceAndReport(decodeTarget, result)" in ui
    # ... and that the seam array still reaches the decode path at all,
    # which is what the old SegmentStarts token was really guarding.
    assert "LogicFilter.BuildSeamIndexArray(" in ui
    assert "decodeCapture.SegmentStarts == null || decodeCapture.SegmentStarts.Length == 0" in ui
    # R603 (8ffa7ed) split the single gap-context call into a Plan/Copy
    # pair so the 32 MB LOH allocation happens OUTSIDE the record lock.
    # The property worth pinning is that both halves are still used and
    # the seams still come back from the copy.
    assert "PlanLatestContiguousWithGapContext(" in ui
    assert "CopyLatestContiguousWithGapContext(" in ui
    assert "_laneMinSamples, 0, 0, liveSeams" in ui and "SegmentStarts = liveSeams" in ui
    assert "live decode window may begin mid-frame" in ui
    assert "LatestContiguousWithGapContext(int maxSamples, out int[] burstStarts)" in live
    # Text/wiring checks only: UI behavior still needs an actual WPF run.
    assert "freezeAfterPushInterruption" in ui and "affected payload was not accepted" in ui
    assert ui.count("no trigger in finite snapshot (Normal mode)") == 2
    assert ui.count('sourceName += " [" + captured.Note + "]";') == 2
    assert "UART bit guides: exact start/data-cell timing" in tests
    assert "I2C bit guides: exact SCL-edge boundaries" in tests
    # The export uses displayed (possibly filtered) data. Segment indices and
    # VCD unknown placeholders do not recover gap duration or raw capture.
    assert "Export the displayed capture as CSV" in xaml
    assert "RAW record as CSV" not in xaml
    assert "gap markers are not saved with real duration" in xaml and "gap markers are not saved with real duration" in ui
    assert "X is an unknown placeholder" in xaml and "X marks unknown intervals" in ui
    assert "comments carry retained-sample indices only" in xaml
    assert "bitBands.Count < 8192" in ui and "8192 / Math.Max(1, _instances.Count)" in ui
    assert "DecoderDisplayOrder.SortChronologically(result)" in ui and "allBands.Add(bitBands[i])" in ui
    assert "source + (band.IsError ? \"ERR: \" : \"\") + band.Label" in chart
    print("R193 acquisition/chart mirror: opt-in overlays, 4x/8x SPI advisory, RX/drop counters, single/dual decoder tracks PASS")


if __name__ == "__main__":
    main()
