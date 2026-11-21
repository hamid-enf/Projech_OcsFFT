#!/usr/bin/env python3
"""Static guard for large .enflog browser boundaries (WPF requires Windows)."""
from pathlib import Path

root = Path(__file__).resolve().parents[2] / 'OcsFFT_Solution/src'
browser = (root / 'OcsFFT.App/Views/ScopeSessionBrowserWindow.cs').read_text()
native = (root / 'OcsFFT.App/Controls/NativeScopeChart.cs').read_text()
signal = (root / 'OcsFFT.App/Views/SignalLabWindow.xaml').read_text()
assert 'private readonly NativeScopeChart _chart' in browser
assert 'private readonly SimpleLineChart _chart' not in browser
# Controls also defines AxisTickStyle (for NativeLinePlot). The native scope
# API takes Charting.Views.AxisTickStyle: disambiguate both builds explicitly.
assert 'using ChartAxisTickStyle = Enf.OcsFFT.Charting.Views.AxisTickStyle;' in browser
assert 'ChartAxisTickStyle.Si, ChartAxisTickStyle.Si' in browser
assert 'Enf.OcsFFT.Charting.Views.AxisTickStyle xTicks' in native
assert '_chart.SetCaptureSparseData(0, window.Seconds, window.Values)' in browser
assert '_session.View(epoch, start, count, 2048)' in browser
assert 'SetResourceReference(StyleProperty, "WindowStyle")' in browser
assert 'Brush.TextDim' in browser and 'Brush.Text' in browser
assert 'UserViewChanged' in browser and '_viewDebounce' in browser
assert 'PanX(-0.8)' in browser and 'PanX(0.8)' in browser
assert '_chart.ZoomIn()' in browser and '_chart.ZoomOut()' in browser
assert 'NavigateEdge(false)' in browser and 'NavigateEdge(true)' in browser
assert '_session.SaveRange(' in browser and '_session.ReadRange(' in browser
assert 'Left-drag = Pan; Right-drag' in native
assert 'Browse large .enflog' in signal and 'Open .enfcap' in signal
print('PASS: native bounded browser, themed header, pan/zoom/navigation, exact cut/editor and distinct capture types')
