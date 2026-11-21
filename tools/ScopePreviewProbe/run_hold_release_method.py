#!/usr/bin/env python3
"""Execute the actual OnDisplayHold method with fake UI members (not WPF)."""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('dotnet', 'csc', 'runtime-dir'):
        parser.add_argument('--' + arg, type=Path, required=True)
    args = parser.parse_args()
    source = SOURCE.read_text(encoding='utf-8-sig')
    method = source.split('private void OnDisplayHold(object sender, RoutedEventArgs e)', 1)[1].split('private long VisibleSampleSpan()', 1)[0]
    program = r'''
using System;
using System.Globalization;
public class RoutedEventArgs : EventArgs {}
public class Label { public object Content; public string Text; }
public class Chart
{
    public int Ranges;
    public void SetXRange(double from, double to) { Ranges++; }
}
public class Pane
{
    private bool _displayHold, _running = true, _triggerMode = true, _viewLocked;
    private bool IsChartRenderMuted;
    private int _captureCount, _holdCapturesAtStart, _searchGeneration;
    private bool _liveSearchBusy, _liveSearchPending;
    private long _holdSamplesAtStart, samples;
    private double _lastWindowT0 = 0.2, _lastWindowSpanSeconds = 1;
    public int DisplayMode, redraws, searches, masks, statuses;
    public Label HoldButton = new Label(), ConfigHint = new Label();
    public Chart ScopeChart = new Chart();
    public bool Held { get { return _displayHold; } }
    private long LifetimeSamples() { return samples; }
    private void RedrawTriggeredVertical() { redraws++; }
    private void RefreshOrInvalidateSearchForNewWindow(bool immediate) { if (immediate) searches++; }
    private void DrawMask(bool forceMarkers = false) { if (forceMarkers) masks++; }
    private void UpdateStatus() { statuses++; }
    private void UpdateSearchLiveBadge() {}
    public void Tick(int count) { samples += count; _captureCount++; }
    public void Toggle() { OnDisplayHold(null, new RoutedEventArgs()); }
    public void SetMode(int mode) { DisplayMode = mode; }
    /* METHOD */
}
public static class Program
{
    static void Check(bool okay, string message)
    {
        if (!okay) throw new Exception("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }
    public static void Main()
    {
        var pane = new Pane();
        pane.Toggle();
        Check(pane.Held && pane.redraws == 0 && (string)pane.HoldButton.Content == "Held",
            "hold starts without redrawing");
        pane.Tick(100);
        Check(pane.Held && pane.redraws == 0, "new capture remains behind the held glass");
        pane.Toggle();
        Check(!pane.Held && pane.redraws == 1 && pane.ScopeChart.Ranges == 1
            && pane.searches == 1 && pane.masks == 1 && pane.ConfigHint.Text.Contains("100 samples"),
            "release reconciles axis, channels, search and mask on the latest capture");
        pane.SetMode(1);
        pane.Toggle(); pane.Tick(20); pane.Toggle();
        Check(pane.redraws == 1 && pane.masks == 1,
            "XY release does not falsely invoke a Y-T-only redraw");
    }
}
'''.replace('/* METHOD */', 'private void OnDisplayHold(object sender, RoutedEventArgs e)' + method)
    with tempfile.TemporaryDirectory(prefix='scope-hold-release-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = args.runtime_dir.resolve()
        subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')] +
                       ['-r:' + str(p) for p in sorted(runtime.glob('*.dll'))] +
                       [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {
                'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(args.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
