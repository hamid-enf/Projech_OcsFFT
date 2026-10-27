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

    for token in ("TryMeasureAverageCycles", "f avg ", "single-cycle bin ~", "public readonly int Track", "_decoderTrackSlots", "DrawDecoderBoundaries",
                  ": new DoubleCollection { 3.0, 2.0 }", "labelMinPx", "rowPixels >= 11.0"):
        assert token in chart, token
    assert "isError, bandTrack * 2 + annotation.Track" in ui
    assert "bandTrack * 2 + 1" in ui
    assert "DecoderBitGridCheck" in ui and "DecoderBitValuesCheck" in ui
    assert "DecoderWordSpansCheck" in ui and "SetDecoderGuideOptions" in chart
    for token in ("DecoderWordSpansCheck", "DecoderBitGridCheck", "DecoderBitValuesCheck"):
        assert token in xaml, token
    assert "IsBitCell" in chart and "_decoderShowBitGrid" in chart
    assert "Replace all inline decoder bands" in chart
    assert "AddBitAnnotations" in uart_bytes and '"b" + bit.ToString(CultureInfo.InvariantCulture)' in uart_bytes
    assert "AddBitAnnotations" in i2c_bytes and "risingEdges[bit + 1]" in i2c_bytes
    assert "UART bit guides: exact start/data-cell timing" in tests
    assert "I2C bit guides: exact SCL-edge boundaries" in tests
    assert "bitBands.Count >= 8192" in ui and "allBands.Add(bitBands[i])" in ui
    assert "source + (band.IsError ? \"ERR: \" : \"\") + band.Label" in chart
    print("R193 acquisition/chart mirror: opt-in overlays, 4x/8x SPI advisory, RX/drop counters, single/dual decoder tracks PASS")


if __name__ == "__main__":
    main()
