#!/usr/bin/env python3
"""Selected in-memory mutations of profiler structural guards, not runtime tests."""
from check_contract import read_sources, check, extract


def mutate(source, key, old, new, method=None):
    data = dict(source)
    text = data[key]
    target = extract(text, method) if method else text
    count = target.count(old)
    if count != 1:
        raise ValueError('missing/ambiguous anchor %s / %r (%d)' % (key, old, count))
    changed = target.replace(old, new, 1)
    data[key] = text.replace(target, changed, 1) if method else changed
    return data


def main():
    source = read_sources()
    errors = check(source)
    if errors:
        print('Baseline contract failed:', errors)
        return 1
    load = 'private async Task LoadProfileCaptureAsync('
    read = 'private static CaptureData ReadProfilerCapture('
    analyze = 'private async Task AnalyzeProfileAsync('
    compute = 'private static Tuple<PowerProfile, PowerProfileTrace> ComputeProfilerResult('
    clear = 'private void ClearResult('
    retire_load = 'private void RetireLoadJob('
    retire_analysis = 'private void RetireAnalysisJob('
    cancel = 'private void OnCancelWork('
    closed = 'private void OnProfilerClosed('
    changed = 'private void OnProfileInputsChanged('
    render = 'private void RenderProfile('
    core = ('public static PowerProfile Analyze(double[] amps, double sampleRateHz,\n'
            '            IList<PowerBand> bands, double voltageVolts, CancellationToken cancellationToken)')
    bands = 'private static List<PowerBand> SnapshotBands('
    classify = 'private static string Classify('
    trace = 'public static PowerProfileTrace Prepare(double[] samples, int maxBuckets,\n            CancellationToken cancellationToken)'
    chart = 'public void SetPreparedStaticData('
    cases = [
        ('gate capacity', 'ui', 'private readonly SemaphoreSlim _profilerWorkGate = new SemaphoreSlim(1, 1)', 'private readonly SemaphoreSlim _profilerWorkGate = new SemaphoreSlim(2, 2)', None),
        ('gate is not global', 'ui', 'private readonly SemaphoreSlim _profilerWorkGate = new SemaphoreSlim(1, 1)', 'private static readonly SemaphoreSlim _profilerWorkGate = new SemaphoreSlim(1, 1)', None),
        ('load event', 'ui', 'await LoadProfileCaptureAsync();', 'LoadProfileCaptureAsync();', 'private async void OnLoad('),
        ('load closed guard', 'ui', 'if (_profilerClosed) return;', 'if (false) return;', load),
        ('retire prior load', 'ui', 'RetireLoadJob();\n            ClearResult();', 'IgnoreRetire();\n            ClearResult();', load),
        ('retire prior analysis', 'ui', 'RetireLoadJob();\n            ClearResult();', 'RetireLoadJob();\n            IgnoreClear();', load),
        ('load identity', 'ui', '_loadJob = job;', '_loadJob = null;', load),
        ('modal identity', 'ui', 'bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);\n                if (_profilerClosed || !object.ReferenceEquals(_loadJob, job)) return;', 'bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);\n                if (_profilerClosed) return;', load),
        ('path snapshot', 'ui', 'string path = dialog.FileName;', 'string path = null;', load),
        ('background load', 'ui', 'await Task.Run(delegate', 'await RunOnUi(delegate', load),
        ('load token at gate', 'ui', '_profilerWorkGate.Wait(token);', '_profilerWorkGate.Wait();', load),
        ('load release', 'ui', '_profilerWorkGate.Release();', 'IgnoreRelease();', load),
        ('load worker touches UI', 'ui', '_profilerWorkGate.Wait(token);', 'var unsafeRead = ShuntBox.Text; _profilerWorkGate.Wait(token);', load),
        ('load stale success', 'ui', '}, token);\n                if (_profilerClosed || !object.ReferenceEquals(_loadJob, job)) return;', '}, token);\n                if (_profilerClosed) return;', load),
        ('load input', 'ui', '_capture = capture;', '_capture = null;', load),
        ('load name', 'ui', '_captureName = captureName;', '_captureName = "wrong";', load),
        ('load stale cancel', 'ui', 'if (!_profilerClosed && job != null && object.ReferenceEquals(_loadJob, job))', 'if (!_profilerClosed)', load),
        ('load stale error', 'ui', 'if (_profilerClosed || (job != null && !object.ReferenceEquals(_loadJob, job))) return;', 'if (_profilerClosed) return;', load),
        ('load owner cleanup', 'ui', 'if (object.ReferenceEquals(_loadJob, job)) _loadJob = null;', '_loadJob = null;', load),
        ('load owner dispose', 'ui', 'job.Dispose();', 'IgnoreDispose();', load),
        ('bounded load', 'ui', 'CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, token)', 'CaptureFile.Load(path)', read),
        ('load ledger validation', 'ui', 'PowerCaptureGuard.ValidateCapture(capture, token);', 'IgnoreValidation(capture);', read),
        ('load cancellation after validation', 'ui', 'PowerCaptureGuard.ValidateCapture(capture, token);\n            token.ThrowIfCancellationRequested();', 'PowerCaptureGuard.ValidateCapture(capture, token);\n            IgnoreCancel();', read),
        ('analyze event', 'ui', 'await AnalyzeProfileAsync();', 'AnalyzeProfileAsync();', 'private async void OnAnalyze('),
        ('block analyze during load', 'ui', 'if (_loadJob != null)', 'if (false)', analyze),
        ('shunt snapshot', 'ui', 'string shuntText = ShuntBox.Text;', 'string shuntText = "";', analyze),
        ('analyze background', 'ui', 'await Task.Run(delegate', 'await RunOnUi(delegate', analyze),
        ('analyze gate cancellation', 'ui', '_profilerWorkGate.Wait(token);', '_profilerWorkGate.Wait();', analyze),
        ('analyze gate release', 'ui', '_profilerWorkGate.Release();', 'IgnoreRelease();', analyze),
        ('analysis touches UI', 'ui', '_profilerWorkGate.Wait(token);', 'var unsafeRead = VoltageBox.Text; _profilerWorkGate.Wait(token);', analyze),
        ('analysis stale success', 'ui', 'if (_profilerClosed || !object.ReferenceEquals(_analysisJob, job)) return;', 'if (_profilerClosed) return;', analyze),
        ('render before commit', 'ui', 'RenderProfile(result, work.Item2);', 'IgnoreRender(result);', analyze),
        ('conditional status', 'ui', 'does not prove continuity', 'proves continuity', analyze),
        ('analysis stale cancel', 'ui', 'if (!_profilerClosed && job != null && object.ReferenceEquals(_analysisJob, job))', 'if (!_profilerClosed)', analyze),
        ('analysis stale error', 'ui', 'if (_profilerClosed || (job != null && !object.ReferenceEquals(_analysisJob, job))) return;', 'if (_profilerClosed) return;', analyze),
        ('analysis owner cleanup', 'ui', 'if (object.ReferenceEquals(_analysisJob, job)) _analysisJob = null;', '_analysisJob = null;', analyze),
        ('analysis owner disposal', 'ui', 'job.Dispose();', 'IgnoreDispose();', analyze),
        ('revalidate capture', 'ui', 'PowerCaptureGuard.ValidateCapture(capture, token);', 'IgnoreValidation(capture);', compute),
        ('shunt token', 'ui', 'PowerProfiler.FromShunt(capture.Samples, shunt, token)', 'PowerProfiler.FromShunt(capture.Samples, shunt, CancellationToken.None)', compute),
        ('profile token', 'ui', 'PowerProfiler.Analyze(amps, capture.SampleRateHz, bands, volts, token)', 'PowerProfiler.Analyze(amps, capture.SampleRateHz, bands, volts, CancellationToken.None)', compute),
        ('trace token', 'ui', 'PowerProfileTraceBuilder.Prepare(amps, ChartPointBudget, token)', 'PowerProfileTraceBuilder.Prepare(amps, ChartPointBudget, CancellationToken.None)', compute),
        ('load retirement signal', 'ui', 'retired.Cancel();', 'IgnoreCancel();', retire_load),
        ('analysis retirement signal', 'ui', 'retired.Cancel();', 'IgnoreCancel();', retire_analysis),
        ('premature dispose', 'ui', 'if (retired != null) retired.Cancel();', 'if (retired != null) { retired.Cancel(); retired.Dispose(); }', retire_load),
        ('clear retires analysis', 'ui', 'RetireAnalysisJob();', 'IgnoreRetire();', clear),
        ('baseline retained', 'ui', '_profile = null;', '_baseline = null; _profile = null;', clear),
        ('settings invalidate', 'ui', 'ClearResult();', 'IgnoreClear();', changed),
        ('cancel load action', 'ui', 'RetireLoadJob();', 'IgnoreRetire();', cancel),
        ('close retires analysis', 'ui', 'RetireAnalysisJob();', 'IgnoreRetire();', closed),
        ('prepared chart', 'ui', 'TraceChart.SetPreparedStaticData(0, trace.Values, trace.SourceCount, trace.Stride, _fs, 0.0);', 'IgnoreTrace();', render),
        ('cancel XAML', 'xaml', 'Click="OnCancelWork"', 'Click="Missing"', None),
        ('legacy Core forwarding', 'core', 'Analyze(amps, sampleRateHz, bands, voltageVolts, CancellationToken.None)', 'Analyze(amps, sampleRateHz, bands, voltageVolts, default(CancellationToken))', 'public static PowerProfile Analyze('),
        ('Core initial cancellation', 'core', 'cancellationToken.ThrowIfCancellationRequested();\n            if (amps == null', 'IgnoreCancel();\n            if (amps == null', core),
        ('Core finite scan cancellation', 'core', 'if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();\n                double value = amps[i];\n                if (!IsFinite(value))', 'IgnoreCancel();\n                double value = amps[i];\n                if (!IsFinite(value))', core),
        ('Core sample scan cancellation', 'core', 'if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();\n                double value = amps[i];\n                double charge =', 'IgnoreCancel();\n                double value = amps[i];\n                double charge =', core),
        ('Core segment finalization', 'core', 'if ((finished++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();\n                segment.MeanAmps', 'IgnoreCancel();\n                segment.MeanAmps', core),
        ('Core state finalization', 'core', 'if ((finished++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();\n                entry.Value.MeanAmps', 'IgnoreCancel();\n                entry.Value.MeanAmps', core),
        ('Core band snapshot cancellation', 'core', 'if ((seen++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();', 'IgnoreCancel();', bands),
        ('Core post-sort cancellation', 'core', 'sorted.Sort(delegate(PowerBand x, PowerBand y) { return x.MinAmps.CompareTo(y.MinAmps); });\n            cancellationToken.ThrowIfCancellationRequested();', 'sorted.Sort(delegate(PowerBand x, PowerBand y) { return x.MinAmps.CompareTo(y.MinAmps); });\n            IgnoreCancel();', bands),
        ('Core large-band scan', 'core', 'if (visited != 0 && (visited & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();', 'IgnoreCancel();', classify),
        ('trace budget', 'trace', 'public const int MaxBuckets = 20000;', 'public const int MaxBuckets = 2000000;', None),
        ('trace finite guard', 'trace', 'if (double.IsNaN(value) || double.IsInfinity(value))\n                            throw', 'if (false)\n                            throw', trace),
        ('trace maximum', 'trace', 'if (value > hi) hi = value;', 'if (value < hi) hi = value;', trace),
        ('trace final cancellation', 'trace', 'cancellationToken.ThrowIfCancellationRequested();\n            return new PowerProfileTrace', 'IgnoreCancel();\n            return new PowerProfileTrace', trace),
        ('chart shape', 'chart', 'expected > 40000 || values.Length != expected', 'false', chart),
        ('chart finite', 'chart', 'double.IsNaN(values[i]) || double.IsInfinity(values[i])', 'false', chart),
        ('chart bucket time mapping', 'chart', 'double bx = t0Seconds + ((long)bucket * stride) / sampleRateHz;', 'double bx = t0Seconds + (double)bucket / sampleRateHz;', chart),
        ('chart uniform origin', 'chart', 'SetLineData(line, values, sampleRateHz, t0Seconds, values.Length);', 'SetLineData(line, values, sampleRateHz, 0.0, values.Length);', chart),
        ('fixture consistency', 'fixture', '_profilerWorkGate.Wait(token);', '_profilerWorkGate.Wait();', load),
        ('runner minimum', 'runner', 'int[] minimum = { 25, 18, 11, 20, 26, 9, 14, 30 }', 'int[] minimum = { 0, 0, 0, 0, 0, 0, 0, 0 }', None),
        ('runner total', 'runner', 'total >= 153', 'true', None),
        ('runner self-test', 'runner', 'failures += power.Failed;', 'failures += 0;', None),
        ('test stale callback', 'windowtests', 'A5 old load callback cannot overwrite', 'missing pin', None),
        ('test checkpoint progress', 'coretests', 'reached && canceled && !wentPast', 'reached && canceled', None),
        ('test chart projection', 'charttests', 'chart.MatchesProjection(input, trace, budget, fs, origin)', 'chart.MatchesProjection(input, trace, budget, fs, 0.0)', None),
        ('self-test registration', 'selftest', 'RunCase("Power/profiler cooperative cancellation and bounded trace", ProfilerCancellationTests.Run);', 'IgnoreSelfTest();', None),
        ('project fixture link', 'project', '../PowerProfilerProbe/WindowChecks.generated.cs', '../Missing.cs', None),
    ]
    killed = invalid = 0
    for name, key, old, new, method in cases:
        try:
            if check(mutate(source, key, old, new, method)): killed += 1
            else: print('SURVIVED:', name)
        except Exception as exc:
            invalid += 1
            print('INVALID:', name, repr(exc))
    ok = killed == len(cases) and invalid == 0
    print('PROFILER ASYNC STATIC GUARD %s: %d/%d (%d invalid)' % ('PASS' if ok else 'FAIL', killed, len(cases), invalid))
    return 0 if ok else 1


if __name__ == '__main__':
    raise SystemExit(main())
