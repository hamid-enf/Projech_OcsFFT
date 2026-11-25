#!/usr/bin/env python3
"""LA primary-native route gate: exact source steps or counted density.

Structural checks are not a Windows render benchmark. The .NET probe and
App self-tests hold the actual time/seam behavior when a compiler is present.
"""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[2] / 'OcsFFT_Solution/src'
slice_src = (root / 'OcsFFT.Charting.Native/NativeLogicSlice.cs').read_text(encoding='utf-8-sig')
trace_src = (root / 'OcsFFT.Charting.Native/NativeTrace.cs').read_text(encoding='utf-8-sig')
adapter = (root / 'OcsFFT.Charting/Views/NativeDigitalLaneChart.cs').read_text(encoding='utf-8-sig')
window = (root / 'OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
probe = (Path(__file__).resolve().parents[2] / 'tools/NativeChartProbe/LogicSliceTests.cs').read_text(encoding='utf-8-sig')
density = (root / 'OcsFFT.Charting.Native/NativeLogicDensity.cs').read_text(encoding='utf-8-sig')

assert 'FromVisibleWords(words, sampleRateHz, laneCount, laneMask,' in slice_src
assert 'visibleMinSec, visibleMaxSec, 0.0);' in slice_src
assert 'double visibleMinSec, double visibleMaxSec, double t0Seconds)' in slice_src
assert 't0Seconds + mid / sampleRateHz < visibleMinSec' in slice_src
assert 't0Seconds + mid / sampleRateHz <= visibleMaxSec' in slice_src
assert 'times[i] = t0Seconds + source / sampleRateHz' in slice_src
assert 'seams.Add(seam)' in slice_src
assert 'breaks[i] = segmentStarts != null ? seams.Contains(source)' in slice_src
assert re.search(r'_segmentStarts\s*=\s*segmentStarts == null \? null : \(int\[\]\)segmentStarts.Clone\(\)', adapter)
assert '_segmentStarts, minSec, maxSec, _t0Seconds' in adapter
assert 'rolling native trace uses t0' in probe
assert 'public const int MaxSamples = 8192' in trace_src
assert 'if (!compressConstantRuns && count > NativeTrace.MaxSamples)' in slice_src
assert 'FromVisibleWordsEdgePreserving' in slice_src
assert '((words[source - 1] ^ words[source]) & laneMask) != 0' in slice_src
assert 'indices.Add(source - 1)' in slice_src and 'indices.Add(source)' in slice_src
assert 'Visible edges and capture seams exceed 8192' in slice_src
assert 'FromVisibleWordsEdgePreserving(_words' in adapter
assert 'long native LA view keeps exact seams' in (root / 'OcsFFT.App/SelfTest/NativeChartingTests.cs').read_text(encoding='utf-8-sig')
assert 'LA LOD refuses oversized edge or seam counts' in probe
assert 'LA dense overview counts every transition and boundary seam' in probe
assert 'if (seam) { breaks++; continue; }' in density
assert 'uint changes = (words[i - 1] ^ words[i]) & laneMask;' in density
assert 'public bool Ambiguous' in density
assert 'CollapseForDisplay(NativeLogicDensity source, int columns)' in density
assert 'edges[lane] += bin.EdgesForLane(lane)' in density
assert 'seams += bin.SeamCount' in density
preview = (root / 'OcsFFT.App/Views/LogicAnalyzerWindow.NativePreview.cs').read_text(encoding='utf-8-sig')
overview = (root / 'OcsFFT.App/Views/NativeLogicDensityWindow.cs').read_text(encoding='utf-8-sig')
assert 'NativeLogicDensityProjection.BuildVisible' in preview
assert 'new NativeLogicDensityWindow(' in preview
assert 'Task.Run(() =>' in preview  # never scan millions of samples on the UI dispatcher
assert 'NativeLogicSlice.FromVisibleWords(_words' in overview  # per-bin exact drill-down
assert 'bin.SeamCount > 0 ? Seam : null' in overview
assert 'NativeLogicDensityProjection.CollapseForDisplay(' in overview
assert 'LA subpixel aggregation preserves ALL transition and seam evidence' in probe
main = (root / 'OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs').read_text(encoding='utf-8-sig')
assert 'LaneChart = new NativeLogicAnalyzerChart();' in window
assert 'LaneChart = new DigitalLaneChart();' not in window
assert 'NativeLogicSlice.FromVisibleWords(_words' in main
assert 'NativeLogicDensityProjection.Build(words' in main
assert 'Task.Run(() =>' in main and 'if (generation != _generation)' in main
assert 'if (trace.BreakBefore(j))' in main
assert 'DecoderBandDensityProjection.Build(_bands' in main
assert 'public event Action<int, double> DecoderBandClicked;' in main
assert 'public event Action MeasureRegionChanged;' in main
assert 'public event EventHandler UserViewChanged;' in main
assert 'SciChart' not in main.split('using System;', 1)[-1]
print('native LA gate: primary route uses source-exact native steps or counted density; overlays and gestures wired (source-only, not WPF) PASS')
