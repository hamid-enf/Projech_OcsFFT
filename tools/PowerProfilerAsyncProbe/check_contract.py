#!/usr/bin/env python3
"""Selected profiler async/trace structural contracts; not a WPF or race proof."""
import importlib.util
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def load(path, name):
    spec = importlib.util.spec_from_file_location(name, str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


extract = load(ROOT / 'tools/CaptureGapProbe/check_scope_stub.py', 'profiler_async_extract').extract_method


def read_sources():
    paths = {
        'ui': 'OcsFFT_Solution/src/OcsFFT.App/Views/PowerProfilerView.xaml.cs',
        'xaml': 'OcsFFT_Solution/src/OcsFFT.App/Views/PowerProfilerView.xaml',
        'core': 'OcsFFT_Solution/src/OcsFFT.Core/Power/PowerProfiler.cs',
        'trace': 'OcsFFT_Solution/src/OcsFFT.Core/Power/PowerProfileTrace.cs',
        'chart': 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeFftChart.cs',
        'selftest': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestHost.cs',
        'selftest_cases': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/ProfilerCancellationTests.cs',
        'fixture': 'tools/PowerProfilerProbe/WindowChecks.generated.cs',
        'windowtests': 'tools/PowerProfilerAsyncProbe/WindowCases.cs',
        'coretests': 'tools/PowerProfilerAsyncProbe/CoreCases.cs',
        'charttests': 'tools/PowerProfilerAsyncProbe/ChartCases.template',
        'runner': 'tools/PowerProfilerAsyncProbe/Program.cs',
        'project': 'tools/PowerProfilerAsyncProbe/PowerProfilerAsyncProbe.csproj',
        'instrumented': 'tools/PowerProfilerAsyncProbe/InstrumentedCore.generated.cs',
        'chartfixture': 'tools/PowerProfilerAsyncProbe/ChartChecks.generated.cs',
    }
    source = {key: (ROOT / value).read_text(encoding='utf-8-sig') for key, value in paths.items()}
    fixturegen = load(ROOT / 'tools/PowerProfilerProbe/check_window_fixture.py', 'profiler_fixture_gen')
    generated = load(HERE / 'check_generated.py', 'profiler_generated_gen')
    source['fixture_expected'] = fixturegen.generated_source()
    source['instrumented_expected'] = generated.instrumented()
    source['chartfixture_expected'] = generated.chart()
    return source


def ordered(body, *parts):
    position = 0
    for part in parts:
        found = body.find(part, position)
        if found < 0:
            return False
        position = found + len(part)
    return True


def check(source):
    problems = []
    def need(condition, reason):
        if not condition: problems.append(reason)
    try:
        ui, xaml, core, trace, chart = (source[key] for key in ('ui', 'xaml', 'core', 'trace', 'chart'))
        need('private readonly SemaphoreSlim _profilerWorkGate = new SemaphoreSlim(1, 1)' in ui,
             'per-window work must share a single gate')
        need('await LoadProfileCaptureAsync();' in extract(ui, 'private async void OnLoad('), 'load event must await its task')
        load_body = extract(ui, 'private async Task LoadProfileCaptureAsync(')
        load_pre, sep, load_rest = load_body.partition('await Task.Run(delegate')
        load_worker, end, load_after = load_rest.partition('}, token);')
        need(bool(sep and end) and ordered(load_pre, 'if (_profilerClosed) return;', 'RetireLoadJob();', 'ClearResult();',
             'job = new CancellationTokenSource();', '_loadJob = job;', 'Window owner = Window.GetWindow(this);',
             'bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);',
             'if (_profilerClosed || !object.ReferenceEquals(_loadJob, job)) return;', 'if (accepted != true)',
             'string path = dialog.FileName;', 'string captureName = System.IO.Path.GetFileName(path);', 'CancellationToken token = job.Token;'),
             'load must retire analysis before the modal dialog and snapshot path/identity')
        need(ordered(load_worker, '_profilerWorkGate.Wait(token);', 'try', 'token.ThrowIfCancellationRequested();',
             'return ReadProfilerCapture(path, token);', 'finally { _profilerWorkGate.Release(); }')
             and not any(name in load_worker for name in ('ShuntBox', 'StatusText', '_capture =', 'dialog.')),
             'load must run behind the cancellable gate without touching UI')
        need(ordered(load_after, 'if (_profilerClosed || !object.ReferenceEquals(_loadJob, job)) return;',
             'ClearResult();', '_capture = capture;', '_captureName = captureName;', 'not verified'),
             'only the current successful load may publish an input')
        need('ConfigureAwait(false)' not in load_body, 'load continuation must return to window context')
        need(ordered(load_body[load_body.find('catch (OperationCanceledException)'):],
             'if (!_profilerClosed && job != null && object.ReferenceEquals(_loadJob, job))', 'Load canceled'),
             'load cancellation must not overwrite a newer job')
        need(ordered(load_body[load_body.find('catch (Exception ex)'):],
             'if (_profilerClosed || (job != null && !object.ReferenceEquals(_loadJob, job))) return;',
             'ClearResult();', 'Cannot load', 'finally', 'if (object.ReferenceEquals(_loadJob, job)) _loadJob = null;', 'job.Dispose();'),
             'load error and owning-source cleanup must be identity guarded')
        read = extract(ui, 'private static CaptureData ReadProfilerCapture(')
        need(ordered(read, 'token.ThrowIfCancellationRequested();', 'CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, token)',
             'token.ThrowIfCancellationRequested();', 'PowerCaptureGuard.ValidateCapture(capture, token);',
             'token.ThrowIfCancellationRequested();', 'return capture;'), 'bounded checksum read and ledger validation need token checkpoints')
        need('await AnalyzeProfileAsync();' in extract(ui, 'private async void OnAnalyze('), 'analyze event must await its task')
        analysis = extract(ui, 'private async Task AnalyzeProfileAsync(')
        before, sep, rest = analysis.partition('await Task.Run(delegate')
        worker, end, after = rest.partition('}, token);')
        need(bool(sep and end) and ordered(before, 'if (_profilerClosed) return;', 'if (_loadJob != null)', 'return;',
             'ClearResult();', 'CaptureData capture = _capture;', 'string captureName = _captureName;',
             'TryParseBands(out bands)', 'TryParseNumber(VoltageBox.Text, out volts)', 'string shuntText = ShuntBox.Text;',
             'job = new CancellationTokenSource();', '_analysisJob = job;', 'CancellationToken token = job.Token;'),
             'analysis must block on current load and snapshot capture/settings on UI')
        need(ordered(worker, '_profilerWorkGate.Wait(token);', 'try', 'token.ThrowIfCancellationRequested();',
             'ComputeProfilerResult(capture, bands, volts, shuntText, token)', 'finally { _profilerWorkGate.Release(); }')
             and not any(control in worker for control in ('ShuntBox', 'VoltageBox', 'BandsBox', 'StatusText', 'TraceChart')),
             'analysis worker must use snapshots behind the cancellable shared gate')
        need('ConfigureAwait(false)' not in analysis and ordered(after,
             'if (_profilerClosed || !object.ReferenceEquals(_analysisJob, job)) return;', 'PowerProfile result = work.Item1;',
             '_fs = capture.SampleRateHz;', 'RenderProfile(result, work.Item2);', '_profile = result;',
             'CONDITIONAL', 'not verified', 'does not prove continuity'),
             'current analysis publishes only after successful bounded render and disclosures')
        need(ordered(analysis[analysis.find('catch (OperationCanceledException)'):],
             'if (!_profilerClosed && job != null && object.ReferenceEquals(_analysisJob, job))', 'ClearResult();', 'Analysis canceled'),
             'analysis cancellation must not overwrite a newer job')
        need(ordered(analysis[analysis.find('catch (Exception ex)'):],
             'if (_profilerClosed || (job != null && !object.ReferenceEquals(_analysisJob, job))) return;',
             'ClearResult();', 'INVALID', 'finally', 'if (object.ReferenceEquals(_analysisJob, job)) _analysisJob = null;', 'job.Dispose();'),
             'render/worker errors must clear only current output and source cleanup must be owned')
        compute = extract(ui, 'private static Tuple<PowerProfile, PowerProfileTrace> ComputeProfilerResult(')
        need(ordered(compute, 'token.ThrowIfCancellationRequested();', 'PowerCaptureGuard.ValidateCapture(capture, token);',
             'token.ThrowIfCancellationRequested();', 'PowerCaptureGuard.ParseOptionalPositive(shuntText',
             'PowerProfiler.FromShunt(capture.Samples, shunt, token)',
             'PowerProfiler.Analyze(amps, capture.SampleRateHz, bands, volts, token)',
             'PowerProfileTraceBuilder.Prepare(amps, ChartPointBudget, token)', 'token.ThrowIfCancellationRequested();', 'return Tuple.Create(result, trace);'),
             'worker must revalidate and forward the token to shunt, profile and trace')
        for signature, field in (('private void RetireLoadJob(', '_loadJob'), ('private void RetireAnalysisJob(', '_analysisJob')):
            body = extract(ui, signature)
            need(ordered(body, 'CancellationTokenSource retired = ' + field + ';', field + ' = null;', 'retired.Cancel();')
                 and 'Dispose(' not in body, 'retirement must signal without disposing a live source: ' + field)
        clear = extract(ui, 'private void ClearResult(')
        need(ordered(clear, 'RetireAnalysisJob();', '_profile = null;', '_fs = 0.0;', 'TraceChart.ClearLine(0);',
             'TraceChart.ClearMarkers();', 'StatesList.Items.Clear();', 'SummaryText.Text', 'CompareText.Text') and '_baseline = null' not in clear,
             'invalidation must retire analysis, clear partial output and retain saved baseline')
        change = extract(ui, 'private void OnProfileInputsChanged(')
        need(ordered(change, 'if (!_viewReady) return;', 'ClearResult();', 'settings changed'), 'changed settings invalidate current analysis')
        cancel = extract(ui, 'private void OnCancelWork(')
        need(ordered(cancel, 'if (_profilerClosed || (_loadJob == null && _analysisJob == null)) return;',
             'RetireLoadJob();', 'ClearResult();', 'Load canceled', 'Analysis canceled'), 'cancel action retires either worker and reports retained input')
        loaded = extract(ui, 'private void OnProfilerLoaded(')
        host_close = extract(ui, 'private void OnProfilerHostClosed(')
        closed = extract(ui, 'private void OnProfilerClosed(')
        need(ordered(closed, '_profilerClosed = true;', 'RetireLoadJob();', 'RetireAnalysisJob();')
             and '_hostWindow.Closed += OnProfilerHostClosed;' in loaded
             and 'OnProfilerClosed(sender, e);' in host_close,
             'parent Window close must retire both hosted UserControl worker types')
        render = extract(ui, 'private void RenderProfile(')
        need(ordered(render, 'TraceChart.SetPreparedStaticData(0, trace.Values, trace.SourceCount, trace.Stride, _fs, 0.0);',
             'Math.Min(profile.Segments.Count, MaxSegmentMarkers)', 'StatesList.Items.Clear();', 'profile.HasEnergy'),
             'render must publish prepared trace and retain marker/energy semantics')
        need(any(element.get('Click') == 'OnCancelWork' for element in ET.fromstring(xaml).iter()), 'XAML must expose Cancel work')
        wrapper = extract(core, 'public static PowerProfile Analyze(')
        need('Analyze(amps, sampleRateHz, bands, voltageVolts, CancellationToken.None)' in wrapper,
             'legacy Core overload must forward to the cancellable overload')
        signature = ('public static PowerProfile Analyze(double[] amps, double sampleRateHz,\n'
                     '            IList<PowerBand> bands, double voltageVolts, CancellationToken cancellationToken)')
        body = extract(core, signature)
        need(ordered(body, 'cancellationToken.ThrowIfCancellationRequested();', 'SnapshotBands(bands, cancellationToken)',
             'if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();', 'if (!IsFinite(value))',
             'if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();', 'Classify(checkedBands, value, cancellationToken)',
             'if ((finished++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();', 'segment.MeanAmps',
             'if ((finished++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();', 'entry.Value.MeanAmps',
             'profile.EnergyJoules', 'cancellationToken.ThrowIfCancellationRequested();', 'return profile;'),
             'Core finite scan, sample classification, segment/state finalization and return must be cancellable')
        bands = extract(core, 'private static List<PowerBand> SnapshotBands(')
        need(ordered(bands, 'if ((seen++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();',
             'cancellationToken.ThrowIfCancellationRequested();', 'sorted.Sort(', 'cancellationToken.ThrowIfCancellationRequested();',
             'if ((i & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();'),
             'band snapshot checks must surround sort and long loops')
        classify = extract(core, 'private static string Classify(')
        need('if (visited != 0 && (visited & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();' in classify,
             'large band scans must observe cancellation')
        prepare = extract(trace, 'public static PowerProfileTrace Prepare(double[] samples, int maxBuckets,\n            CancellationToken cancellationToken)')
        need('public const int MaxBuckets = 20000;' in trace and ordered(prepare,
             'cancellationToken.ThrowIfCancellationRequested();', 'maxBuckets < 1 || maxBuckets > MaxBuckets',
             '((long)samples.Length + maxBuckets - 1) / maxBuckets', 'stride == 1 ? buckets : checked(buckets * 2)',
             'if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();', 'double.IsNaN(value) || double.IsInfinity(value)',
             'if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();', 'double.IsNaN(value) || double.IsInfinity(value)',
             'if (value < lo) lo = value;', 'if (value > hi) hi = value;', 'cancellationToken.ThrowIfCancellationRequested();',
             'return new PowerProfileTrace(values, samples.Length, stride);'), 'trace must retain finite extrema, bounded values and cancellation')
        uniform = extract(chart, 'public void SetLineData(int line, double[] samples, double sampleRateHz, double x0, int maxPoints)')
        need(ordered(uniform, 'if (line < 0 || line >= LineCount) return;', 'if (samples == null)',
             'double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0',
             'var ls = _lines[line];', 'ls.Kind = LineKind.Uniform;', 'ls.UniformY = samples;',
             'ls.X0 = x0;', 'ls.Dx = 1.0 / sampleRateHz;', 'ls.ParamX = null;', 'ls.ParamY = null;',
             'ComputeUniformBounds(ls);', 'InvalidatePlot(true);'),
             'NativeFftChart uniform handoff must retain the prepared trace and sample-time mapping')
        parametric = extract(chart, 'public void SetParametricData(int line, double[] xs, double[] ys)')
        need(ordered(parametric, 'if (line < 0 || line >= LineCount) return;', 'if (xs == null || ys == null)',
             'ls.Kind = LineKind.Parametric;', 'ls.ParamX = xs;', 'ls.ParamY = ys;',
             'ls.UniformY = null;', 'ComputeParametricBounds(ls);', 'InvalidatePlot(true);'),
             'NativeFftChart envelope handoff must retain paired x/y arrays')
        prepared = extract(chart, 'public void SetPreparedStaticData(')
        need(ordered(prepared, 'if (line < 0 || line >= LineCount) return;', 'if (values == null)',
             'sourceCount < 1 || stride < 1 || stride > sourceCount',
             'long bucketCount = ((long)sourceCount + stride - 1) / stride;',
             'long expected = stride == 1 ? bucketCount : bucketCount * 2;',
             'expected > 40000 || values.Length != expected',
             'double lastX = t0Seconds + ((bucketCount - 1) * stride) / sampleRateHz;',
             'double.IsNaN(lastX) || double.IsInfinity(lastX)',
             'double.IsNaN(values[i]) || double.IsInfinity(values[i])',
             'SetLineData(line, values, sampleRateHz, t0Seconds, values.Length);', 'return;',
             'double[] x = _preparedXScratch[line];', 'for (int bucket = 0; bucket < bucketCount; bucket++)',
             'double bx = t0Seconds + ((long)bucket * stride) / sampleRateHz;',
             'x[bucket * 2] = bx;', 'x[bucket * 2 + 1] = bx;', 'SetParametricData(line, x, values);'),
             'prepared chart must validate shape, bound the handoff and preserve uniform/envelope time mapping')
        need('RunCase("Power/profiler cooperative cancellation and bounded trace", ProfilerCancellationTests.Run);' in source['selftest']
             and source['selftest_cases'].count('SelfTestHost.Check') >= 8, 'real Core self-test must retain focused pins')
        need(source['fixture'] == source['fixture_expected'] and source['instrumented'] == source['instrumented_expected']
             and source['chartfixture'] == source['chartfixture_expected'], 'all generated synthetic fixtures must match the sources')
        for pin in ('int[] minimum = { 25, 18, 11, 20, 26, 9, 14, 30 }', 'total >= 153',
                    'power.Passed < 140', 'failures += power.Failed;', 'PROF-A1..A8 PASS'):
            need(pin in source['runner'], 'runner minimum or failure gate missing: ' + pin)
        for pin in ('A4 newer callback can publish before old callback', 'A5 old load callback cannot overwrite',
                    'A6 separate windows may load concurrently', 'A7 the real ', 'A8 modal reentrancy',
                    'A8 deterministic cancel/error/success cycle'):
            need(pin in source['windowtests'], 'fake UI lifecycle test pin missing: ' + pin)
        for pin in ('reached && canceled && !wentPast', 'real Core sees cancellation triggered by its band enumerator', 'trace-envelope'):
            need(pin in source['coretests'], 'Core cancellation test pin missing: ' + pin)
        for pin in ('1,200 NativeFftChart projections', 'projections match prepared values and time coordinates',
                    'chart.MatchesProjection(input, trace, budget, fs, origin)',
                    'both extrema are projected at their bucket-start time',
                    'invalid calls and line indices leave the prior chart state untouched'):
            need(pin in source['charttests'], 'chart parity test pin missing: ' + pin)
        need('../PowerProfilerProbe/WindowChecks.generated.cs' in source['project'], 'runner must link the extracted profiler handlers')
    except Exception as exc:
        problems.append('profiler async contract extraction failed: %r' % exc)
    return problems


def main():
    problems = check(read_sources())
    for problem in problems: print('[FAIL]', problem)
    if problems: return 1
    print('Profiler async and bounded chart static contract PASS (structural checks only).')
    return 0


if __name__ == '__main__':
    sys.exit(main())
