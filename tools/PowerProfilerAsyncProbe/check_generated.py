#!/usr/bin/env python3
"""Generate test-only native-chart bodies and instrumented Core checkpoints.

The instrumented copy is not the product assembly; no WPF rendering is run.
Assertions additionally exercise the real Core implementation.
"""
import importlib.util
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('profiler_extract', ROOT / 'tools/CaptureGapProbe/check_scope_stub.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
extract = module.extract_method


def mutate_method(source, signature, changes):
    body = extract(source, signature)
    modified = body
    for old, new, count in changes:
        if modified.count(old) != count:
            raise ValueError('changed/ambiguous anchor: %s %r (%s)' % (signature, old, modified.count(old)))
        modified = modified.replace(old, new, 1)
    if source.count(body) != 1:
        raise ValueError('ambiguous extracted method: ' + signature)
    return source.replace(body, modified, 1)


def instrumented():
    src = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Power/PowerProfiler.cs').read_text(encoding='utf-8-sig')
    signature = ('public static PowerProfile Analyze(double[] amps, double sampleRateHz,\n'
                 '            IList<PowerBand> bands, double voltageVolts, CancellationToken cancellationToken)')
    checkpoint = 'if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();'
    # The remaining count goes from two to one when each loop is rewritten.
    src = mutate_method(src, signature, [
        (checkpoint, 'if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("finite", i); cancellationToken.ThrowIfCancellationRequested(); }', 2),
        (checkpoint, 'if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("samples", i); cancellationToken.ThrowIfCancellationRequested(); }', 1),
        ('if ((finished++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();',
         'if ((finished++ & 1023) == 0) { ProfilerInstrumentation.Hit("segments", finished - 1); cancellationToken.ThrowIfCancellationRequested(); }', 2),
        ('if ((finished++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();',
         'if ((finished++ & 1023) == 0) { ProfilerInstrumentation.Hit("states", finished - 1); cancellationToken.ThrowIfCancellationRequested(); }', 1),
        ('            cancellationToken.ThrowIfCancellationRequested();\n            return profile;',
         '            ProfilerInstrumentation.Hit("finish", amps.Length);\n            cancellationToken.ThrowIfCancellationRequested();\n            return profile;', 1),
    ])
    src = mutate_method(src, 'private static List<PowerBand> SnapshotBands(', [
        ('if ((seen++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();',
         'if ((seen++ & 1023) == 0) { ProfilerInstrumentation.Hit("bands", seen - 1); cancellationToken.ThrowIfCancellationRequested(); }', 1),
        ('sorted.Sort(delegate(PowerBand x, PowerBand y) { return x.MinAmps.CompareTo(y.MinAmps); });',
         'sorted.Sort(delegate(PowerBand x, PowerBand y) { return x.MinAmps.CompareTo(y.MinAmps); });\n            ProfilerInstrumentation.Hit("sort", sorted.Count);', 1),
        ('if ((i & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();',
         'if ((i & 1023) == 0) { ProfilerInstrumentation.Hit("overlap", i); cancellationToken.ThrowIfCancellationRequested(); }', 1),
    ])
    src = mutate_method(src, 'private static string Classify(', [
        ('if (visited != 0 && (visited & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();',
         'if (visited != 0 && (visited & 1023) == 0) { ProfilerInstrumentation.Hit("classify", visited); cancellationToken.ThrowIfCancellationRequested(); }', 1),
    ])
    namespace = 'namespace Enf.OcsFFT.Core.Power'
    if src.count(namespace) != 1:
        raise ValueError('Core namespace anchor changed')
    src = src.replace(namespace, 'namespace Enf.OcsFFT.Core.ProfilerInstrumented', 1)
    src = src.replace('{\n    /// <summary>One current band', '''{
    public static class ProfilerInstrumentation
    {
        public static Action<string, int> Callback;
        public static void Hit(string phase, int index) { Action<string, int> hook = Callback; if (hook != null) hook(phase, index); }
    }
    /// <summary>One current band''', 1)
    trace = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Power/PowerProfileTrace.cs').read_text(encoding='utf-8-sig')
    trace = mutate_method(trace, 'public static PowerProfileTrace Prepare(double[] samples, int maxBuckets,\n            CancellationToken cancellationToken)', [
        (checkpoint, 'if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("trace-copy", i); cancellationToken.ThrowIfCancellationRequested(); }', 2),
        (checkpoint, 'if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("trace-envelope", i); cancellationToken.ThrowIfCancellationRequested(); }', 1),
        ('            cancellationToken.ThrowIfCancellationRequested();\n            return new PowerProfileTrace(values, samples.Length, stride);',
         '            ProfilerInstrumentation.Hit("trace-finish", samples.Length);\n            cancellationToken.ThrowIfCancellationRequested();\n            return new PowerProfileTrace(values, samples.Length, stride);', 1),
    ])
    if trace.count(namespace) != 1: raise ValueError('trace namespace anchor changed')
    trace = trace.replace(namespace, 'namespace Enf.OcsFFT.Core.ProfilerInstrumented', 1)
    trace = trace[trace.index('namespace Enf.OcsFFT.Core.ProfilerInstrumented'):]
    return ('// Generated TEST-ONLY instrumented copies; not product Core.\n' + src + '\n' + trace)


def chart():
    src = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeFftChart.cs').read_text(encoding='utf-8-sig')
    uniform = extract(src, 'public void SetLineData(int line, double[] samples, double sampleRateHz, double x0, int maxPoints)')
    parametric = extract(src, 'public void SetParametricData(int line, double[] xs, double[] ys)')
    prepared = extract(src, 'public void SetPreparedStaticData(')
    template = (HERE / 'ChartCases.template').read_text(encoding='utf-8')
    if template.count('%METHODS%') != 1: raise ValueError('chart template anchor changed')
    methods = uniform + '\n' + parametric + '\n' + prepared
    return '// Generated test-only NativeFftChart extraction; not WPF.\n' + template.replace('%METHODS%', methods)


def main():
    files = {'InstrumentedCore.generated.cs': instrumented(), 'ChartChecks.generated.cs': chart()}
    verify = sys.argv[1:] == ['--verify']
    if sys.argv[1:] not in ([], ['--verify']):
        print('Usage: python check_generated.py [--verify]', file=sys.stderr)
        return 2
    for name, contents in files.items():
        path = HERE / name
        if verify:
            if not path.is_file() or path.read_text(encoding='utf-8') != contents:
                print('Out-of-date generated fixture:', name)
                return 1
        else:
            path.write_text(contents, encoding='utf-8', newline='\n')
            print('Generated', path)
    print('Profiler chart and instrumented Core fixtures match production sources.')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
