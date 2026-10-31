#!/usr/bin/env python3
"""Mutation-check the pure and fake-WPF chart probes using scratch copies.

Each mutant must COMPILE and then FAIL a probe assertion. Product files are
never modified. This is a limited test-quality check, not a WPF bench test.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NATIVE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting.Native'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Workbench.cs'
PURE = ROOT / 'tools/NativeChartProbe/Program.cs'
STUB = ROOT / 'tools/NativeChartWpfStubProbe'
MODEL = [NATIVE / 'NativeTrace.cs', NATIVE / 'NativeViewport.cs', NATIVE / 'NativeProjection.cs',
         NATIVE / 'NativeChartDocument.cs', NATIVE / 'NativeDocumentProjection.cs', NATIVE / 'NativeAxisTicks.cs',
         NATIVE / 'NativeDenseAnalog.cs', NATIVE / 'NativeDenseProjection.cs']
COMMON = MODEL + [APP / 'ChartLabSamples.cs']
CASES = [
    ('break marker ignored', False, NATIVE / 'NativeProjection.cs', 'trace.BreakBefore(i) || ', ''),
    ('nonfinite values not gaps', False, NATIVE / 'NativeProjection.cs',
     ' || !NativeTrace.IsFinite(y0) || !NativeTrace.IsFinite(y1)', ''),
    ('digital incorrectly rendered as analog', False, NATIVE / 'NativeProjection.cs',
     'if (trace.Mode == NativeTraceMode.DigitalStep)', 'if (trace.Mode == NativeTraceMode.Analog)'),
    ('pointer anchor ignored', False, NATIVE / 'NativeViewport.cs',
     'double anchor = view.XMin + anchorFraction * view.XSpan;', 'double anchor = view.XMin + 0.5 * view.XSpan;'),
    ('pan not clamped', False, NATIVE / 'NativeViewport.cs',
     'Math.Max(dataMin, Math.Min(dataMax - view.XSpan, view.XMin + shift))', 'view.XMin + shift'),
    ('precision guard removed', False, NATIVE / 'NativeProjection.cs',
     'const double maxNormalized = 1048576.0;', 'const double maxNormalized = double.MaxValue;'),
    ('lab mislabeled SIM', False, CORE, 'return WorkbenchInstrumentTier.DevelopmentLab;',
     'return WorkbenchInstrumentTier.SimulationDemo;'),
    ('lab not after audio', False, CORE,
     'new Instrument(AudioAnalyzer, "Audio Analyzer"),\n            new Instrument(NativeChartLab, "ENF Chart Lab"),',
     'new Instrument(NativeChartLab, "ENF Chart Lab"),\n            new Instrument(AudioAnalyzer, "Audio Analyzer"),'),
    ('demo gap filled', False, APP / 'ChartLabSamples.cs',
     'for (int i = 460; i <= 500; i++) y[i] = double.NaN;', 'for (int i = 460; i <= 500; i++) y[i] = 0;'),
    ('clean analog includes artifacts', False, APP / 'ChartLabSamples.cs',
     'AnalogClean() { return BuildAnalog(false); }', 'AnalogClean() { return BuildAnalog(true); }'),
    ('clean digital includes artifacts', False, APP / 'ChartLabSamples.cs',
     'DigitalClean() { return BuildDigital(false); }', 'DigitalClean() { return BuildDigital(true); }'),
    ('clean digital wrong edge', False, APP / 'ChartLabSamples.cs',
     '0, 1, 1, 0, 0 };', '0, 0, 1, 0, 0 };'),
    ('digital button disconnected', True, APP / 'NativeChartLabWindow.cs',
     'digital.Click += delegate { LoadDigital(false); };', ''),
    ('synthetic label removed', True, APP / 'NativeChartLabWindow.cs',
     'EXPERIMENTAL · SYNTHETIC DATA ONLY · NO BOARD INPUT', 'EXPERIMENTAL · LIVE DATA'),
    ('default is artifact fixture', True, APP / 'NativeChartLabWindow.cs',
     '_chart.PointerChanged += OnPointerChanged;\n            LoadAnalog(false);',
     '_chart.PointerChanged += OnPointerChanged;\n            LoadAnalog(true);'),
    ('default amplitude cropped', True, APP / 'NativeChartLabWindow.cs',
     '_chart.SetTrace(trace, testArtifacts ? -1.4 : -0.8, testArtifacts ? 1.4 : 0.8);',
     '_chart.SetTrace(trace, testArtifacts ? -1.4 : -0.4, testArtifacts ? 1.4 : 0.4);'),
    ('wheel direction reversed', True, NATIVE / 'NativeChartSurface.cs',
     'e.Delta > 0 ? 0.8 : 1.25', 'e.Delta > 0 ? 1.25 : 0.8'),
    ('wheel hit test removed', True, NATIVE / 'NativeChartSurface.cs',
     'if (!HasData || plot.IsEmpty || !plot.Contains(pos) || e.Delta == 0) return;',
     'if (!HasData || plot.IsEmpty || e.Delta == 0) return;'),
    ('fit button disconnected', True, APP / 'NativeChartLabWindow.cs',
     'fit.Click += delegate { _chart.Fit(); };', 'fit.Click += delegate { _chart.InvalidateVisual(); };'),
    ('zoom-in button disconnected', True, APP / 'NativeChartLabWindow.cs',
     'zoomIn.Click += delegate { _chart.ZoomIn(); };', ''),
    ('pan-right button reversed', True, APP / 'NativeChartLabWindow.cs',
     'panRight.Click += delegate { _chart.PanRight(); };', 'panRight.Click += delegate { _chart.PanLeft(); };'),
    ('failed projection publishes stale trace', True, NATIVE / 'NativeChartSurface.cs',
     'NativeProjectionSet next = NativeDocumentProjection.Build(document, fit, document.FullMask);',
     '_document = document;\n            _fit = fit;\n            NativeProjectionSet next = NativeDocumentProjection.Build(document, fit, document.FullMask);'),
    ('lost capture still drags', True, NATIVE / 'NativeChartSurface.cs',
     'protected override void OnLostMouseCapture(MouseEventArgs e)\n        {\n            _pressPending = false;',
     'protected override void OnLostMouseCapture(MouseEventArgs e)\n        {\n            _pressPending = true;'),
    ('left click disabled', True, NATIVE / 'NativeChartSurface.cs',
     'if (click) ZoomAt((pos.X - plot.Left) / plot.Width, 0.5);', 'if (click) InvalidateVisual();'),
    ('left click ignores anchor', True, NATIVE / 'NativeChartSurface.cs',
     'if (click) ZoomAt((pos.X - plot.Left) / plot.Width, 0.5);', 'if (click) ZoomAt(0.5, 0.5);'),
    ('right click zooms in', True, NATIVE / 'NativeChartSurface.cs',
     'ZoomAt((pos.X - plot.Left) / plot.Width, 2.0);', 'ZoomAt((pos.X - plot.Left) / plot.Width, 0.5);'),
    ('small jitter treated as drag', True, NATIVE / 'NativeChartSurface.cs',
     'private const double DragThreshold = 4.0;', 'private const double DragThreshold = 0.0;'),
    ('drag release also zooms', True, NATIVE / 'NativeChartSurface.cs',
     'if (click) ZoomAt((pos.X - plot.Left) / plot.Width, 0.5);', 'if (_document != null) ZoomAt((pos.X - plot.Left) / plot.Width, 0.5);'),
    ('zero horizontal drag reports false edge', True, NATIVE / 'NativeChartSurface.cs',
     'if (shift != 0.0) PanBy(shift);', 'PanBy(shift);'),
    ('drag pans backwards', True, NATIVE / 'NativeChartSurface.cs',
     'double shift = -((pos.X - _lastDragX) / plot.Width) * _view.XSpan;',
     'double shift = ((pos.X - _lastDragX) / plot.Width) * _view.XSpan;'),
    ('fixture switch keeps capture', True, NATIVE / 'NativeChartSurface.cs',
     'if (_pressPending)\n            {\n                _pressPending = false;\n                _dragging = false;\n                ReleaseMouseCapture();\n            }', ''),
    ('pointer Y inverted', True, NATIVE / 'NativeChartSurface.cs',
     'y = _view.YMax - _pointerYFraction * _view.YSpan;', 'y = _view.YMin + _pointerYFraction * _view.YSpan;'),
    ('pointer claimed as measurement', True, APP / 'NativeChartLabWindow.cs',
     ': "Pointer: move over plot (position only; not a measurement).";', ': "Pointer: move over plot for measurement.";'),
    ('pointer stale after navigation', True, APP / 'NativeChartLabWindow.cs',
     '            UpdatePointerText();\n        }\n\n        private void OnPointerChanged',
     '        }\n\n        private void OnPointerChanged'),
    ('full and zoomed states reversed', True, APP / 'NativeChartLabWindow.cs',
     '(_chart.IsFullView ? "FULL VIEW" : "ZOOMED VIEW")', '(_chart.IsFullView ? "ZOOMED VIEW" : "FULL VIEW")'),
    ('peak label loses intentional warning', True, APP / 'NativeChartLabWindow.cs',
     'Analog TEST: intentional peak at 0.268 s', 'Analog TEST: peak at 0.268 s'),
    ('build identity hidden', True, APP / 'NativeChartLabWindow.cs',
     'Title = "ENF Chart Lab — Experimental · " + BuildInfo.Id;', 'Title = "ENF Chart Lab — Experimental";'),
    ('series array aliases caller', False, NATIVE / 'NativeChartDocument.cs',
     'var copy = (NativeChartSeries[])series.Clone();', 'var copy = series;'),
    ('time union ignores earlier trace', False, NATIVE / 'NativeChartDocument.cs',
     'xMin = Math.Min(xMin, item.Trace.XAt(0));', 'xMin = item.Trace.XAt(0);'),
    ('digital lane bound increased', False, NATIVE / 'NativeChartDocument.cs',
     'public const int MaxDigitalLanes = 16;', 'public const int MaxDigitalLanes = 17;'),
    ('duplicate names made case sensitive', False, NATIVE / 'NativeChartDocument.cs',
     'StringComparer.OrdinalIgnoreCase', 'StringComparer.Ordinal'),
    ('layout mode mismatch accepted', False, NATIVE / 'NativeChartDocument.cs',
     'if ((layout == NativeChartLayout.AnalogOverlay) != isAnalog)',
     'if ((layout == NativeChartLayout.AnalogOverlay) != isAnalog && series.Length == 0)'),
    ('invalid visibility bits allowed', False, NATIVE / 'NativeDocumentProjection.cs',
     'visibleMask < 0 || (visibleMask & ~document.FullMask) != 0', 'visibleMask < 0'),
    ('series visibility ignored', False, NATIVE / 'NativeDocumentProjection.cs',
     'if ((visibleMask & (1 << i)) == 0) continue;', 'if ((visibleMask & (1 << i)) == int.MinValue) continue;'),
    ('series identities lost', False, NATIVE / 'NativeDocumentProjection.cs',
     'layers.Add(new NativeProjectedSeries(i, segments));', 'layers.Add(new NativeProjectedSeries(0, segments));'),
    ('synthetic lane gap filled', False, APP / 'ChartLabSamples.cs',
     'for (int i = 48; i <= 56; i++) y[i] = double.NaN;', 'for (int i = 48; i <= 56; i++) y[i] = 0;'),
    ('synthetic lane seam bridged', False, APP / 'ChartLabSamples.cs',
     'breaks[96] = true;', 'breaks[96] = false;'),
    ('visibility change refits viewport', True, NATIVE / 'NativeChartSurface.cs',
     'PublishView(_view, next);', 'PublishView(_fit, next);'),
    ('lane rows stacked on top of each other', True, NATIVE / 'NativeChartSurface.cs',
     'double top = lanes ? plot.Top + row * plot.Height / rows : plot.Top;', 'double top = plot.Top;'),
    ('lane colors lose series identity', True, NATIVE / 'NativeChartSurface.cs',
     'DigitalPalette[layer.SeriesIndex % DigitalPalette.Length]', 'DigitalPalette[0]'),
    ('digital pointer claims a vertical value', True, NATIVE / 'NativeChartSurface.cs',
     'if (_document != null && _document.Layout == NativeChartLayout.DigitalLanes && _document.Count > 1)\n            {\n                x = double.NaN;\n                return false;\n            }',
     'if (_document != null && _document.Layout == NativeChartLayout.DigitalLanes && _document.Count > 1) { x = double.NaN; }'),
    ('document switch retains stale pointer', True, NATIVE / 'NativeChartSurface.cs',
     '_hasPointer = false; // a new record can change the plot\'s label gutter', ''),
    ('pointer callback before document publication', True, NATIVE / 'NativeChartSurface.cs',
     'PublishView(fit, next);\n            if (hadPointer) NotifyPointerChanged();',
     'if (hadPointer) NotifyPointerChanged();\n            PublishView(fit, next);'),
    ('digital banks swapped', True, APP / 'NativeChartLabWindow.cs',
     'group == 0 ? 0x00FF : (group == 1 ? 0xFF00 : 0xFFFF)', 'group == 0 ? 0xFF00 : (group == 1 ? 0x00FF : 0xFFFF)'),
    ('gap lanes button disconnected', True, APP / 'NativeChartLabWindow.cs',
     'lanesGap.Click += delegate { LoadLanes(true); };', ''),
    ('digital pointer called a measurement', True, APP / 'NativeChartLabWindow.cs',
     '+ " s, " + position + " (position only; not a measurement)";', '+ " s, " + position + " (measurement)";'),
    ('analog legend color mismatched', True, APP / 'NativeChartLabWindow.cs',
     '"● B", Solid(0xB7, 0xE8, 0x7B)', '"● B", Solid(0x57, 0xD5, 0xEC)'),
    ('hidden analog legend not marked', True, APP / 'NativeChartLabWindow.cs',
     '(_chart.VisibleMask & 2) != 0 ? "● B" : "○ B (hidden)"', '"● B"'),
    ('dense x aliases caller', False, NATIVE / 'NativeDenseAnalog.cs', '_x = (double[])x.Clone();', '_x = x;'),
    ('dense y aliases caller', False, NATIVE / 'NativeDenseAnalog.cs', '_y = (double[])y.Clone();', '_y = y;'),
    ('dense breaks alias caller', False, NATIVE / 'NativeDenseAnalog.cs', '(bool[])breakBefore.Clone()', 'breakBefore'),
    ('dense capacity silently increased', False, NATIVE / 'NativeDenseAnalog.cs',
     'public const int MaxSamples = 262144;', 'public const int MaxSamples = 262145;'),
    ('gap buckets incorrectly visible', False, NATIVE / 'NativeDenseProjection.cs',
     'HasRange = !gap && count > 0;', 'HasRange = count > 0;'),
    ('dense seam ignored', False, NATIVE / 'NativeDenseProjection.cs', 'record.BreakBefore(i) || ', ''),
    ('dense nonfinite endpoints ignored', False, NATIVE / 'NativeDenseProjection.cs',
     ' || !NativeTrace.IsFinite(record.YAt(i - 1))\n                    || !NativeTrace.IsFinite(record.YAt(i))', ''),
    ('gap diff fails to start', False, NATIVE / 'NativeDenseProjection.cs', 'gapDiff[start]++;', 'gapDiff[start] += 0;'),
    ('upper extrema replaced by minima', False, NATIVE / 'NativeDenseProjection.cs',
     'maxs[bin] = Math.Max(maxs[bin], y);', 'maxs[bin] = Math.Min(maxs[bin], y);'),
    ('envelope bin limit removed', False, NATIVE / 'NativeDenseProjection.cs',
     'binCount < 1 || binCount > MaxBins', 'binCount < 1'),
    ('last viewport sample excluded', False, NATIVE / 'NativeDenseProjection.cs',
     'if (record.XAt(mid) <= x) lo = mid + 1; else hi = mid;',
     'if (record.XAt(mid) < x) lo = mid + 1; else hi = mid;'),
    ('outside seam neighbour ignored', False, NATIVE / 'NativeDenseProjection.cs',
     'int i = Math.Max(1, first); i < lastEdge;', 'int i = Math.Max(1, first + 1); i < lastEdge;'),
    ('detail threshold excludes boundary', False, NATIVE / 'NativeDenseProjection.cs',
     'count <= MaxDetailSamples', 'count < MaxDetailSamples'),
    ('unsafe crossing mislabelled detail', False, NATIVE / 'NativeDenseProjection.cs',
     'return new NativeDenseView(envelope, null, candidate);', 'return new NativeDenseView(envelope, new NativeSegment[0], false);'),
    ('fixture dense peak removed', False, APP / 'ChartLabSamples.cs', 'y[20000] = 1.2;', 'y[20000] = 0.0;'),
    ('axis numeric rounding too coarse', False, NATIVE / 'NativeAxisTicks.cs',
     ' || Math.Abs(parsed - values[i]) > minStep * 0.01', ''),
    ('dense button disconnected', True, APP / 'NativeChartLabWindow.cs', 'dense.Click += delegate { LoadDense(); };', ''),
    ('dense mask bands not drawn', True, NATIVE / 'NativeChartSurface.cs',
     'if (_denseGeometry != null) DrawDenseGaps(dc, plot, _denseGeometry.BucketSummary);', ''),
    ('dense masked count hidden', True, APP / 'NativeChartLabWindow.cs',
     '+ " finite samples masked"', '+ " samples"'),
    ('dense resize leaves stale buckets', True, NATIVE / 'NativeChartSurface.cs',
     'if (bins != _denseGeometry.BucketSummary.BinCount)', 'if (bins == _denseGeometry.BucketSummary.BinCount)'),
    ('dense pointer callback before publication', True, NATIVE / 'NativeChartSurface.cs',
     'PublishDenseView(fit, next);\n            if (hadPointer) NotifyPointerChanged();',
     'if (hadPointer) NotifyPointerChanged();\n            PublishDenseView(fit, next);'),
    ('dense detail legend not updated', True, APP / 'NativeChartLabWindow.cs',
     '_legend.Text = _chart.IsDenseDetail ? DenseDetailLegend\n                : (_chart.DenseDetailUnavailable ? DenseRefusedLegend : DenseRangeLegend);',
     '_legend.Text = DenseRangeLegend;'),
    ('time label overlap allowed', True, NATIVE / 'NativeChartSurface.cs',
     'label.Width > plot.Width || left < previousRight + 4', 'label.Width > plot.Width'),
    ('long axis gutter not expanded', True, NATIVE / 'NativeChartSurface.cs',
     'left = Math.Max(left, 12.0 + Label(ticks.LabelAt(i), dpi, TextBrush).Width);', 'left = 50.0;'),
    ('unsafe detail refusal hidden', False, NATIVE / 'NativeDenseProjection.cs',
     'return new NativeDenseView(envelope, null, candidate);', 'return new NativeDenseView(envelope, null, false);'),
    ('unsafe detail UI warning hidden', True, APP / 'NativeChartLabWindow.cs',
     'if (_chart.DenseDetailUnavailable) display += " · detail unavailable: numeric safety";', ''),
    ('time tick marks omitted', True, NATIVE / 'NativeChartSurface.cs',
     'dc.DrawLine(BorderPen, new Point(tickX, plot.Bottom), new Point(tickX, plot.Bottom + 3));',
     'dc.DrawLine(BorderPen, new Point(tickX, plot.Bottom), new Point(tickX, plot.Bottom));'),
    ('small trace cap not enforced', False, NATIVE / 'NativeTrace.cs', 'x.Length > MaxSamples', 'false'),
    ('dense capacity not enforced', False, NATIVE / 'NativeDenseAnalog.cs', 'x.Length > MaxSamples', 'false'),
    ('dense bucket count hidden', True, APP / 'NativeChartLabWindow.cs', ' + " total bins · " + ', ' + " bins · " + '),
    ('legend description returned to horizontal wrap panel', True, APP / 'NativeChartLabWindow.cs',
     'legendRow.Children.Add(_legend);', 'legendKeys.Children.Add(_legend);'),
    ('legend description wrapping disabled', True, APP / 'NativeChartLabWindow.cs',
     '_legend = new TextBlock { Foreground = Solid(0xB6, 0xC4, 0xD4), TextWrapping = TextWrapping.Wrap };',
     '_legend = new TextBlock { Foreground = Solid(0xB6, 0xC4, 0xD4), TextWrapping = TextWrapping.NoWrap };'),
    ('isolated detail samples warning hidden', True, APP / 'NativeChartLabWindow.cs',
     ' Isolated samples are not drawn as points.', ''),
    ('dense wheel accidentally disabled', True, NATIVE / 'NativeChartSurface.cs',
     'if (!HasData || plot.IsEmpty || !plot.Contains(pos) || e.Delta == 0) return;',
     'if (_document == null || plot.IsEmpty || !plot.Contains(pos) || e.Delta == 0) return;'),
]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--dotnet', required=True)
    p.add_argument('--csc', required=True)
    p.add_argument('--runtime-dir', required=True)
    p.add_argument('--out', required=True)
    args = p.parse_args()
    rt = Path(args.runtime_dir).resolve()
    out = Path(args.out).resolve()
    if out == ROOT or ROOT in out.parents or not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file():
        p.error('use a scratch --out and a valid .NET Core 3.1 --runtime-dir')
    out.mkdir(parents=True, exist_ok=True)
    references = ['-r:' + str(f) for f in sorted(rt.glob('*.dll'))]
    base = [args.dotnet, args.csc, '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
            '-target:exe', '-warnaserror+'] + references
    killed = 0
    with tempfile.TemporaryDirectory(prefix='native-chart-mutants-', dir=str(out)) as tmp:
        temp = Path(tmp)
        for i, (name, fake, target, old, new) in enumerate(CASES):
            text = target.read_text(encoding='utf-8-sig')
            if text.count(old) != 1:
                raise RuntimeError(name + ': mutation anchor not unique')
            mutant = temp / ('mutant_' + str(i) + '.cs')
            mutant.write_text(text.replace(old, new, 1), encoding='utf-8')
            sources = list(COMMON)
            if fake:
                sources += [NATIVE / 'NativeChartSurface.cs', APP / 'NativeChartLabWindow.cs',
                            ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs',
                            STUB / 'FakeWpf.cs', STUB / 'Program.cs', STUB / 'DenseUiTests.cs']
            else:
                sources += [CORE, PURE, ROOT / 'tools/NativeChartProbe/DenseTests.cs']
            sources = [mutant if f == target else f for f in sources]
            dll = temp / ('Mutant' + str(i) + '.dll')
            config = temp / ('Mutant' + str(i) + '.runtimeconfig.json')
            config.write_text(json.dumps({'runtimeOptions': {'tfm': 'netcoreapp3.1',
                'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
            compile_result = subprocess.run(base + ['-out:' + str(dll)] + list(map(str, sources)),
                                            cwd=str(ROOT), capture_output=True, text=True)
            if compile_result.returncode or not dll.is_file():
                raise RuntimeError(name + ': mutant did not compile; invalid mutation\n' + compile_result.stdout + compile_result.stderr)
            result = subprocess.run([args.dotnet, str(dll)], cwd=str(ROOT), capture_output=True, text=True)
            if result.returncode == 0 or 'FAIL:' not in result.stdout:
                raise RuntimeError(name + ': mutant was not rejected by a named assertion\n' + result.stdout + result.stderr)
            killed += 1
            print('CAUGHT:', name, flush=True)
    print('MUTATION PROBE: {}/{} compilable mutants caught by named assertions'.format(killed, len(CASES)))
    print('No product files changed; this does not validate real WPF or hardware.')


if __name__ == '__main__':
    main()
