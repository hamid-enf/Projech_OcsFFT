#!/usr/bin/env python3
"""R192 regression mirror: pin the R189 tuple contract and independent chart mode switch."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def compact(words, mask=0xFFFF):
    if not words:
        return []
    out = [(0, words[0] & mask)]
    prev = words[0] & mask
    for i, word in enumerate(words[1:], 1):
        here = word & mask
        if here != prev:
            out.append((i, here))
            prev = here
    return out


def main():
    raw = [0x0001 | (0x007C if i & 1 else 0) for i in range(4096)]
    unmasked = compact(raw)
    masked = compact(raw, 0x0003)
    assert len(unmasked) == 4096
    # CompactMasked returns (sample-offset, logic-state), NOT (state, run-length).
    assert masked == [(0, 0x0001)]
    assert len(raw) == 4096

    selftest = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")
    for check in (
        '"R189: unmasked RLE retains all 4096 alternating transitions"',
        '"R189: masked RLE is one (offset=0, state=0x0001) transition; sample count remains 4096"',
        '"R189: SET_LOGIC appends exact lane-mask TLV 5A 02 03 00"',
        '"R189: Either-edge qualifier is recognized as an edge condition"',
        '"R189: first matching Either-edge with D1 high is sample 2"',
        '"R189: last matching Either-edge with D1 high through sample 5 is sample 4"',
        '"R189: compiled matcher accepts either transition and rejects no-transition"',
    ):
        assert check in selftest, f"missing diagnostic assertion: {check}"
    assert 'r189MaskedRuns[0].Value == 4096' not in selftest

    enc = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs").read_text(encoding="utf-8-sig")
    xaml = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml").read_text(encoding="utf-8-sig")
    assert 'SelectionChanged="OnLaneDockSelectionChanged"' in xaml
    # R677: the TYPE changed, the CONTRACT did not. This mirror exists to
    # pin the independent Rack/Encoder chart lifecycle -- two separate
    # instances so an encoder zoom can never overwrite rack data, the
    # encoder collapsed until selected. The Digital Output window now
    # instantiates our own engine instead of the vendor control, which is
    # the whole point of the new phase; retiring this mirror over a
    # renamed element would have thrown away a live law to avoid editing
    # one line of it.
    assert '<charting:NativeDigitalLaneChart x:Name="LaneChart" />' in xaml
    assert '<charting:NativeDigitalLaneChart x:Name="EncoderChart" Visibility="Collapsed" />' in xaml
    assert '<charting:DigitalLaneChart ' not in xaml, "the vendor chart is back in the Digital Output window"
    assert "ProcessLaneDockSelection(LaneDock.SelectedIndex);" in enc
    assert "LaneChart.Visibility = Visibility.Collapsed;" in enc
    assert "EncoderChart.Visibility = Visibility.Visible;" in enc
    assert "EncoderChart.Visibility = Visibility.Collapsed;" in enc
    assert "LaneChart.Visibility = Visibility.Visible;" in enc
    assert "RestoreRackChartAfterEncoder" not in enc
    import re
    lane_chart_calls = re.findall(r"\bLaneChart\.(\w+)", enc)
    assert set(lane_chart_calls) == {"Visibility"}, lane_chart_calls
    assert "LaneChart.ClearAll" not in enc and "LaneChart.ShowCapture" not in enc
    assert "_previewSpanSeconds = spanSec;" not in enc
    print("R192 mirror: RLE tuple semantics + 7 diagnostic assertions + independent Rack/Encoder chart lifecycle (now on the native engine) PASS")


if __name__ == "__main__":
    main()
