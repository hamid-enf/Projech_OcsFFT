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


def main():
    assert samples_per_clock([4] * 12) == 4
    assert samples_per_clock([8] * 12) == 8
    assert samples_per_clock([5, 5, 5, 5, 16, 16, 16, 16]) == 5
    one, n1 = track_rows([0, 0, 0])
    two, n2 = track_rows([0, 1, 0, 1])
    assert n1 == 1 and one[0] == 0
    assert n2 == 2 and two[0] == 0 and two[1] == 1

    xaml = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml").read_text(encoding="utf-8-sig")
    ui = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs").read_text(encoding="utf-8-sig")
    live = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveRecord.cs").read_text(encoding="utf-8-sig")
    spi = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/SpiDecoder.cs").read_text(encoding="utf-8-sig")
    chart = (ROOT / "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs").read_text(encoding="utf-8-sig")
    tests = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")

    for name in ("NavigatorCheck", "TimelineCheck"):
        line = next(line for line in xaml.splitlines() if f'x:Name="{name}"' in line)
        assert "IsChecked=\"True\"" not in line
    assert "MarkerCheck.IsChecked = true" not in ui
    assert "OnToggleDecks(null, new RoutedEventArgs())" in ui

    assert "TotalAppendedSamples" in live and "_totalAppended += count" in live
    for token in (" request ", " / timer ", "host RX", "LatestContiguous(4096)", "stream drops", "ring evicted", "enabled lanes identical"):
        assert token in ui, token
    assert "samplesPerClock < 8.0" in spi and "8 or more are recommended" in spi
    assert "R193: SPI sample-quality warning" in tests

    for token in ("public readonly int Track", "_decoderTrackSlots", "DrawDecoderBoundaries",
                  "StrokeDashArray = new DoubleCollection { 3.0, 2.0 }", "labelMinPx", "rowPixels >= 11.0"):
        assert token in chart, token
    assert "isError, bandTrack, decoder.Name" in ui
    assert "source + (band.IsError ? \"ERR: \" : \"\") + band.Label" in chart
    print("R193 acquisition/chart mirror: opt-in overlays, 4x/8x SPI advisory, RX/drop counters, single/dual decoder tracks PASS")


if __name__ == "__main__":
    main()
