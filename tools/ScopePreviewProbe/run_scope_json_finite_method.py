#!/usr/bin/env python3
"""Run real ScopeExport writer against strict JSON parsing and gap samples.

The lightweight Json stub mirrors the repository's legacy float tokens;
this is not a full WPF/SaveFileDialog or .NET Framework execution.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeExport.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    program = r'''
using System;
using System.IO;
using System.Globalization;
using System.Text.Json;
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.Core
{
    public static class NumericGuard
    {
        public static void PositiveFinite(double n, string name)
        { if (!(n > 0) || double.IsInfinity(n)) throw new ArgumentOutOfRangeException(name); }
    }
    public static class Json
    {
        internal static string FormatDouble(double v)
        {
            if (double.IsNaN(v)) return "NaN";
            if (double.IsPositiveInfinity(v)) return "Infinity";
            if (double.IsNegativeInfinity(v)) return "-Infinity";
            return v.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
class Program
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
    public static void Main()
    {
        var gap = new double[][] { new[] { 1.0, double.NaN, 3.0 } };
        // First demonstrate the old path's output with the REAL writer.
        var report = new StringWriter(CultureInfo.InvariantCulture);
        try { ScopeExport.WriteJson(report, gap, new[] { "CH1" }, 1000, 0, "gap"); }
        catch (ArgumentException) { }
        string raw = report.ToString();
        bool badJson = false;
        if (raw.Length > 0)
        {
            try { using (var parsed = JsonDocument.Parse(raw)) { } }
            catch (JsonException) { badJson = true; }
        }
        Console.WriteLine("OBSERVATION: bytes=" + raw.Length + " nonfinite_token=" + raw.Contains("NaN")
            + " strict_json_invalid=" + badJson);
        Check(raw.Length == 0, "non-finite JSON rejected BEFORE any output byte");
        var w = new StringWriter(CultureInfo.InvariantCulture);
        bool refused = false;
        try { ScopeExport.WriteJson(w, gap, new[] { "CH1" }, 1000, 0, "gap"); }
        catch (ArgumentException ex) { refused = ex.Message.Contains("non-finite"); }
        Check(refused && w.ToString().Length == 0, "gap NaN rejected without a partial JSON document");
        w = new StringWriter(CultureInfo.InvariantCulture);
        refused = false;
        try { ScopeExport.WriteJson(w, new[] { new[] { 1.0, double.PositiveInfinity } },
            new[] { "CH1" }, 1000, 0, "infinite"); }
        catch (ArgumentException) { refused = true; }
        Check(refused && w.ToString().Length == 0, "infinite sample rejected without a partial document");
        w = new StringWriter(CultureInfo.InvariantCulture);
        refused = false;
        try { ScopeExport.WriteJson(w, new[] { new[] { 1.0 } },
            new[] { "CH1" }, 1000, double.NaN, "bad origin"); }
        catch (ArgumentException) { refused = true; }
        Check(refused && w.ToString().Length == 0, "non-finite origin rejected before document head");
        // A discarded leading prefix is not serialized by the END-aligned
        // schema, so only the samples actually exported need the scan.
        string finite = ScopeExport.ToJson(new[] { new[] { double.NaN, 1.0, 2.0 },
            new[] { 4.0, 5.0 } }, new[] { "CH1", "CH2" }, 1000, -.001, "tail");
        using (var parsed = JsonDocument.Parse(finite))
            Check(parsed.RootElement.GetProperty("channels")[0].GetProperty("samples")[0].GetDouble() == 1,
                "finite common tail remains parseable despite discarded prefix gap");
        string csv = ScopeExport.ToCsv(gap, new[] { "CH1" }, 1000, 0);
        Check(csv.Contains("0.001,NaN"), "CSV retains its explicit gap sentinel");
    }
}
'''
    with tempfile.TemporaryDirectory(prefix='scope-json-finite-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(program)
        runtime = a.runtime_dir.resolve()
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll')]
                       + ['-r:' + str(dll) for dll in sorted(runtime.glob('*.dll'))]
                       + [str(CORE), str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
