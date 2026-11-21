#!/usr/bin/env python3
"""Run real SessionFile.Save/Load against tampered but checksum-valid headers.

Uses the repository's synthetic Framework JSON reader on CoreCLR, not actual
Windows/.NET Framework, WPF, or a hardware capture.
"""
import argparse
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / 'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs'


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core'):
        p.add_argument('--' + name, type=Path, required=True)
    a = p.parse_args()
    code = r'''
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Enf.OcsFFT.Core.Capture;
class Program
{
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }
    static string ChangeCount(string input, string value)
    {
        byte[] bytes = File.ReadAllBytes(input);
        int length = BitConverter.ToInt32(bytes, 8);
        string header = Encoding.UTF8.GetString(bytes, 12, length);
        var pattern = new Regex("(\\\"channel_counts\\\"\\s*:\\s*\\[\\s*)2(\\s*\\])");
        if (!pattern.IsMatch(header)) throw new Exception("Missing channel count in golden session header");
        string altered = pattern.Replace(header, m => m.Groups[1].Value + value + m.Groups[2].Value, 1);
        byte[] head = Encoding.UTF8.GetBytes(altered);
        string output = Path.Combine(Path.GetDirectoryName(input), "modified-" + value + ".enfsession");
        using (var stream = new FileStream(output, FileMode.Create, FileAccess.Write))
        {
            stream.Write(bytes, 0, 8);
            byte[] size = BitConverter.GetBytes(head.Length);
            stream.Write(size, 0, 4);
            stream.Write(head, 0, head.Length);
            stream.Write(bytes, 12 + length, bytes.Length - 12 - length);
        }
        return output;
    }
    static bool Refused(string path)
    {
        try { SessionFile.Load(path); return false; }
        catch (InvalidDataException) { return true; }
    }
    static void Main()
    {
        string path = Path.Combine(Path.GetTempPath(), "session-count-" + Guid.NewGuid().ToString("N") + ".enfsession");
        try
        {
            var doc = new SessionDocument();
            doc.Captures.Add(new SessionCapture {
                SampleRateHz = 1000, Channels = new[] { new double[] { 4, 5 } } });
            SessionFile.Save(path, doc);
            Check(SessionFile.Load(path).Captures[0].Channels[0].Length == 2,
                "unmodified saved session still round-trips");
            string fractional = ChangeCount(path, "2.5");
            Check(Refused(fractional), "fractional channel count is corrupt, not silently truncated to two");
            File.Delete(fractional);
            string overflow = ChangeCount(path, "4294967298");
            Check(Refused(overflow), "out-of-range long cannot wrap to a small channel count");
            File.Delete(overflow);
            string whole = ChangeCount(path, "2.0");
            Check(SessionFile.Load(whole).Captures[0].Channels[0].Length == 2,
                "integral double spelling remains a valid two-sample count");
            File.Delete(whole);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
'''
    with tempfile.TemporaryDirectory(prefix='session-count-') as tmp:
        out = Path(tmp)
        (out / 'Program.cs').write_text(code)
        core = a.core.resolve()
        shutil.copyfile(core, out / core.name)
        runtime = a.runtime_dir.resolve()
        refs = ['-r:' + str(x) for x in sorted(runtime.glob('*.dll'))]
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:library', '-out:' + str(out / 'System.Web.Extensions.dll')]
                       + refs + [str(MODEL)], cwd=out, check=True)
        subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+',
                        '-target:exe', '-out:' + str(out / 'Probe.dll'), '-r:' + str(core)]
                       + refs + [str(out / 'Program.cs')], cwd=out, check=True)
        (out / 'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
        subprocess.run([str(a.dotnet), str(out / 'Probe.dll')], cwd=out, check=True, timeout=20)


if __name__ == '__main__':
    main()
