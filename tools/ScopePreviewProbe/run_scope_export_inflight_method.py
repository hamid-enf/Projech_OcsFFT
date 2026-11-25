#!/usr/bin/env python3
"""Exercise the real scope Export handler with controlled, overlapping workers.

Synthetic SaveFileDialog/Dispatcher/writers; real handler and real StreamWriter
file-open order. This is not WPF, a real dialog, or a physical capture.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    source = APP.read_text(encoding='utf-8-sig')
    begin = 'private void OnExportData(object sender, RoutedEventArgs e)'
    method = begin + source.split(begin, 1)[1].split('private void RetireReferenceRead()', 1)[0]
    # Strip the following method's comment; it is harmless in the synthetic class.
    program = r'''
using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using Enf.OcsFFT.Core.Signals;
namespace System.Windows { public class RoutedEventArgs : EventArgs { } }
namespace Microsoft.Win32
{
    public class SaveFileDialog
    {
        public string Title, Filter, FileName;
        public int FilterIndex = 1;
        public bool? ShowDialog(object owner)
        {
            FileName = Program.Destination;
            return true;
        }
    }
}
namespace Enf.OcsFFT.Core.Audio
{
    public enum WavDepth { Float32 }
    public static class WavFile
    {
        public static void Write(string path, double[][] data, double rate, WavDepth depth) { throw new Exception("unexpected WAV"); }
    }
}
namespace Enf.OcsFFT.Core.Signals
{
    public static class MatExport
    {
        public static void Save(string path, Dictionary<string, double[]> data) { throw new Exception("unexpected MAT"); }
    }
    public static class ScopeWavExport
    {
        public static bool TryDepthForFilter(int index, out Enf.OcsFFT.Core.Audio.WavDepth depth)
        {
            depth = Enf.OcsFFT.Core.Audio.WavDepth.Float32;
            return false;
        }
        public static double[][] Prepare(double[][] data, double rate, Enf.OcsFFT.Core.Audio.WavDepth depth)
        { throw new Exception("unexpected WAV"); }
    }
    public static class ScopeExport
    {
        public static readonly ManualResetEventSlim FirstAtRowCount = new ManualResetEventSlim();
        public static readonly ManualResetEventSlim ReleaseFirst = new ManualResetEventSlim();
        private static int _calls;
        public static int RowCount(double[][] data)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                FirstAtRowCount.Set();
                if (!ReleaseFirst.Wait(10000)) throw new Exception("first worker was not released");
            }
            if (data[0][0] == 3) throw new InvalidOperationException("simulated validation failure");
            return data[0].Length;
        }
        public static void RequireFiniteJsonNumbers(double[][] data, double t0) { }
        public static void WriteJson(TextWriter w, double[][] data, string[] names,
            double rate, double t0, string source, Action<long> progress) { throw new Exception("unexpected JSON"); }
        public static void WriteCsv(TextWriter w, double[][] data, string[] names,
            double rate, double t0, Action<long> progress) { w.Write(data[0][0].ToString(CultureInfo.InvariantCulture)); }
    }
}
class ProbeDispatcher
{
    public int CallbackCount;
    public void BeginInvoke(Action action)
    {
        action();
        Interlocked.Increment(ref CallbackCount);
    }
}
class ProbeHint { public string Text; }
class Pane
{
    public readonly ProbeHint ConfigHint = new ProbeHint();
    public readonly ProbeDispatcher Dispatcher = new ProbeDispatcher();
    private int _exportGeneration;
    private bool _exportInFlight;
    public int CollectCalls;
    public bool Busy { get { return _exportInFlight; } }
    private double[][] CollectExportChannels(out string[] names, out double fs,
        out double t0, out string source, out string refusal)
    {
        int number = ++CollectCalls;
        names = new[] { "CH1" }; fs = 1000; t0 = 0; source = "probe"; refusal = null;
        return new[] { new[] { (double)number } };
    }
    public void Export() { OnExportData(null, new RoutedEventArgs()); }
    private void ExportProgressR67(int generation, long done) { }
    /* METHOD */
}
class Program
{
    public static string Destination;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
    static void WaitFor(Func<bool> condition, string label)
    {
        if (!SpinWait.SpinUntil(condition, 10000)) throw new Exception("Timeout: " + label);
    }
    public static void Main()
    {
        Destination = Path.Combine(Path.GetTempPath(), "scope-export-race-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            var pane = new Pane();
            pane.Export(); // worker A stops at RowCount, BEFORE the destination is opened
            Check(ScopeExport.FirstAtRowCount.Wait(10000), "first export pauses before destination open");
            pane.Export(); // same path selected: must be refused while A owns the destination
            bool refused = pane.CollectCalls == 1;
            if (!refused)
            {
                WaitFor(() => pane.Dispatcher.CallbackCount >= 1, "second worker completed");
                Console.WriteLine("BEFORE: newer export wrote " + File.ReadAllText(Destination));
            }
            ScopeExport.ReleaseFirst.Set();
            WaitFor(() => pane.Dispatcher.CallbackCount >= (refused ? 2 : 2), "first worker completed and gate released");
            string saved = File.ReadAllText(Destination);
            if (!refused)
                Console.WriteLine("BEFORE: older export overwrote newer result with " + saved);
            Check(refused && saved == "1", "in-flight export prevents a later job from racing the same file");
            Check(!pane.Busy, "success closes the writer and releases the gate");
            pane.Export(); // a completed worker must allow a new export
            WaitFor(() => pane.Dispatcher.CallbackCount >= 4, "subsequent export completed");
            Check(pane.CollectCalls == 2 && File.ReadAllText(Destination) == "2",
                "after completion a fresh export can write normally");
            pane.Export(); // third export fails validation before opening destination
            WaitFor(() => pane.Dispatcher.CallbackCount >= 6, "failed export completed");
            Check(!pane.Busy && File.ReadAllText(Destination) == "2",
                "validation failure releases the gate without truncating the previous file");
            pane.Export();
            WaitFor(() => pane.Dispatcher.CallbackCount >= 8, "export after failure completed");
            Check(pane.CollectCalls == 4 && File.ReadAllText(Destination) == "4",
                "export is possible again after a worker error");
        }
        finally
        {
            ScopeExport.ReleaseFirst.Set();
            if (File.Exists(Destination)) File.Delete(Destination);
        }
    }
}
'''.replace('/* METHOD */', method)
    with tempfile.TemporaryDirectory(prefix='scope-export-inflight-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = a.runtime_dir.resolve()
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=30)


if __name__ == '__main__':
    main()
