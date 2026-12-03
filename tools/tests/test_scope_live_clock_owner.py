#!/usr/bin/env python3
"""Exercise the actual owner-transition method without WPF, plus source-order guards.

Pass a dotnet SDK executable as the first argument. The harness compiles the
actual BeginLiveView method extracted from the production window with stubbed
file/UI dependencies, and the real exchange clock guard. It does not construct
a WPF window or run the real worker or a board.
"""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
EXCHANGE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/PlanarFrameExchange.cs'


def method(text, signature):
    start = text.index(signature)
    first = text.index('{', start)
    depth = 0
    for n in range(first, len(text)):
        if text[n] == '{':
            depth += 1
        elif text[n] == '}':
            depth -= 1
            if depth == 0:
                return text[start:n + 1]
    raise ValueError('unterminated method ' + signature)


def wiring_ok(text):
    try:
        rolling = method(text, 'private void StartRolling()')
        triggered = method(text, 'private void StartTriggered(')
        history = method(text, 'private void LoadHistoryEntry(')
        session = method(text, 'private void PrepareSessionOwner()')
        owner = method(text, 'private void BeginLiveView(bool configuredRun)')
        return (rolling.index('TryBuildSources(out error, false)') < rolling.index('BeginLiveView(true)')
                and triggered.index('TryBuildSources(out error, true)') < triggered.index('BeginLiveView(true)')
                and 'BeginLiveView(false)' in history and 'BeginLiveView(false)' in session
                and owner.count('_activeSampleRate =') == 1
                and 'if (!configuredRun) _activeSampleRate = SelectedSampleRate();' in owner
                and 'RetireFileViewJobs();' in owner and '_loadedCapture = null;' in owner)
    except ValueError:
        return False


HARNESS_PREFIX = r'''using System;
using Enf.OcsFFT.App.Views;
class StubChart { public bool Cleared; public void ClearAll() { Cleared = true; } }
class Harness {
    object _rollingFrozenTraceNote = new object(), _loadedCapture = new object();
    object _fileTraceNote = new object(), _zoomTraceNote = new object(), _mathTraceNote = new object();
    object _refDisplayNote = new object(), _loadedFileName = new object(), _loadedBigPath = new object();
    object _loadedBigHeader = new object(), _deepWindowFileSamples = new object();
    StubChart ScopeZoomChart = new StubChart();
    long _loadedBigCount = 3, _deepWindowFileStart = 2;
    double _deepWindowFileRate = 99, _activeSampleRate, selected;
    bool _lazyDisplayFailed = true, retired, updated, goHidden;
    double SelectedSampleRate() { return selected; }
    void RetireFileViewJobs() { retired = true; }
    void UpdateTraceNotices() { updated = true; }
    void ShowGoControls(bool b) { goHidden = !b; }
'''
HARNESS_SUFFIX = r'''
    static void Require(bool b, string message) { if (!b) throw new Exception(message); }
    static void Exercise(double dial, double grid, int decim) {
        var h = new Harness { selected = dial, _activeSampleRate = grid / decim };
        h.BeginLiveView(true);
        Require(h._activeSampleRate == grid / decim, "configured clock overwritten: dial=" + dial + " grid=" + grid + " decim=" + decim);
        Require(h.retired && h.updated && h.goHidden && h.ScopeZoomChart.Cleared
            && h._loadedCapture == null && h._loadedFileName == null && h._loadedBigPath == null
            && h._loadedBigCount == 0 && h._loadedBigHeader == null && h._deepWindowFileStart == -1
            && h._deepWindowFileSamples == null && h._deepWindowFileRate == 0 && !h._lazyDisplayFailed,
            "file owner cleanup changed");
        Require(PlanarFrameExchange<object>.ClockMatches(grid, h._activeSampleRate * decim), "worker would reject actual grid");
        var ex = new PlanarFrameExchange<object>(new[] { new object(), new object(), new object() });
        object slot; var ix = ex.SelectWrite(out slot); ex.Publish(ix);
        long revision; int read = ex.Acquire(out slot, out revision);
        Require(read == ix && revision == 1, "published frame not acquired"); ex.Release(read);
        var history = new Harness { selected = dial, _activeSampleRate = 12345 };
        history.BeginLiveView(false);
        Require(history._activeSampleRate == dial && history._loadedCapture == null, "non-run owner no longer resets file clock");
    }
    static int Main() {
        double[,] values = { {2160000,2162162}, {2170000,2162162}, {2600000,2608696},
          {2700000,2696629}, {2800000,2790698}, {2900000,2891566}, {2500000,2500000}, {3000000,3000000} };
        for (int i = 0; i < values.GetLength(0); i++) foreach (int d in new[] {1,2,4}) Exercise(values[i,0], values[i,1], d);
        Exercise(1000, 3700, 4); // configured low-rate decimator, not dial or previous file
        Console.WriteLine("PASS actual BeginLiveView method: configured echo/decimation, history cleanup, clock guard and exchange");
        return 0;
    }
}
'''


def main():
    text = SOURCE.read_text(encoding='utf-8-sig')
    assert wiring_ok(text), 'run owner wiring failed'
    assert not wiring_ok(text.replace('BeginLiveView(true);   // a configured live run', 'BeginLiveView(false);   // a configured live run', 1)), 'rolling mutation escaped'
    assert not wiring_ok(text.replace('BeginLiveView(true);   // preserve the configured clock', 'BeginLiveView(false);   // preserve the configured clock', 1)), 'triggered mutation escaped'
    print('PASS rolling/triggered/history owner-order structural guard and mutations')
    dotnet = sys.argv[1] if len(sys.argv) > 1 else shutil.which('dotnet')
    if not dotnet:
        raise SystemExit('dotnet SDK required for behavioral harness (not a WPF test)')
    dotnet = str(Path(dotnet).resolve())
    body = method(text, 'private void BeginLiveView(bool configuredRun)')
    with tempfile.TemporaryDirectory(prefix='scope-owner-') as directory:
        d = Path(directory)
        (d / 'Harness.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>netcoreapp3.1</TargetFramework><LangVersion>latest</LangVersion></PropertyGroup></Project>')
        (d / 'PlanarFrameExchange.cs').write_text(EXCHANGE.read_text())
        def run(source):
            (d / 'Program.cs').write_text(HARNESS_PREFIX + source + HARNESS_SUFFIX)
            return subprocess.run([dotnet, 'run', '--project', str(d / 'Harness.csproj'), '-c', 'Release'],
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=os.environ.copy())
        ok = run(body)
        if ok.returncode:
            raise SystemExit('behavioral harness failed:\n' + ok.stdout)
        print(ok.stdout.strip())
        old = body.replace('if (!configuredRun) _activeSampleRate = SelectedSampleRate();', '_activeSampleRate = SelectedSampleRate();')
        assert old != body
        failed = run(old)
        if failed.returncode == 0 or 'configured clock overwritten' not in failed.stdout:
            raise SystemExit('old behavior was not caught:\n' + failed.stdout)
        print('PASS behavioral negative control: previous unconditional reset reproduces the rate mismatch')


if __name__ == '__main__':
    main()
