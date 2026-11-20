#!/usr/bin/env python3
"""Counted LA decoder density. Mirror, not a WPF execution/board test."""
from pathlib import Path
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
policy = (root / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/DecoderBandDensity.cs').read_text()
chart = (root / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs').read_text(encoding='utf-8-sig')
ui = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
tests = (root / 'OcsFFT_Solution/src/OcsFFT.App/SelfTest/NativeChartingTests.cs').read_text()
xaml = ET.parse(root / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml').getroot()
xname = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
assert any(e.get(xname) == 'DecodeChartDensityText' for e in xaml.iter())
for assertion in ('DecoderBandPolicy.ShowBand(', 'DecoderBandPolicy.CrossesGap(',
                  'result.Add(band.Lane, bin, band.IsError, band.IsBitCell)',
                  'if (_starts[idx]++ == 0) OccupiedCells++',
                  'band.StartSeconds < viewMin || band.StartSeconds > viewMax'):
    assert assertion in policy, assertion
native = (root / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs').read_text()
window = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
assert 'LaneChart = new NativeLogicAnalyzerChart();' in window
assert 'BandDensityActive = offered > MaxBoxes;' in native
assert 'DecoderBandDensityProjection.Build(_bands' in native
assert 'if (beforeLimit > BandBoxBudget)' in chart  # legacy renderer remains for other callers
assert 'RenderBandDensity(gaps);' in chart
assert 'NotifyBandViewRendered();' in chart
assert 'LaneChart.BandViewRendered += delegate { UpdateChartDensityStatus(); };' in ui
assert 'BandDensityErrors' in ui and 'error starts (red)' in ui
assert 'LA dense bands: all 6,252 starts and the one error' in tests
# Simulate the pure bin contract with a worst-placed error. Unlike 240
# selected boxes the cell result MUST retain it while bounding WPF objects.
def project(starts, errors, bins):
    count = [0] * bins
    bad = [0] * bins
    for i, t in enumerate(starts):
        b = min(bins - 1, int(t * bins))
        count[b] += 1
        bad[b] += i in errors
    return count, bad
starts = [i / 6252 for i in range(6252)]
count, bad = project(starts, {3101}, 80)
assert sum(count) == 6252 and sum(bad) == 1 and sum(x > 0 for x in count) <= 80
assert bad[int(starts[3101] * 80)] == 1
# Negative controls: old uniform 240-sampling could omit the one bad
# event entirely. A histogram without error bits would also conceal it.
uniform = {int(i * 6252 / 240) for i in range(240)}
assert 3101 not in uniform
assert sum(project(starts, set(), 80)[1]) == 0
print('LA band density: 6252/6252 starts, 1/1 error, <=240 painted cells; seam/visibility guards PASS (source-backed, not WPF)')
