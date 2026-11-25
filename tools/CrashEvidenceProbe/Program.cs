// Actual CrashWatch + Log compiled as a separate synthetic Core assembly.
// This is a Linux/.NET Core probe, not a Windows, WER, debugger or WPF test.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Diagnostics;
[assembly: AssemblyVersion("2.3.4.5")]

internal static class Program
{
    private static int passed, failed;
    private static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (ok) passed++; else failed++;
    }

    private static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("mode and scratch directory required");
        string dir = args[1];
        Log.Init(null);
        CrashWatch.Install(dir);
        if (args[0] == "unwritable")
        {
            Check("report failure is contained when the directory is a file",
                CrashWatch.WriteReport(new Exception("test"), "fixture") == null);
        }
        else if (args[0] == "report")
        {
            try { throw new InvalidOperationException("crash-evidence-marker"); }
            catch (InvalidOperationException) { }
            string path = CrashWatch.WriteReport(new ApplicationException("fatal-fixture"), "fixture");
            string text = path == null ? "" : File.ReadAllText(path);
            Check("managed report contains the actual entry assembly version, not Core version",
                text.Contains("version : 2.3.4.5 (entry assembly)") && text.Contains("core    : 1.2.3.4"));
            Check("managed report contains the fatal location and message",
                text.Contains("where   : fixture") && text.Contains("System.ApplicationException: fatal-fixture"));
            Check("managed report advertises the real optional WER script and folder",
                text.Contains("tools\\diagnostics\\Enable-CrashDumps.ps1")
                && text.Contains("C:\\OcsFFT-Dumps") && !text.Contains("scripts\\Enable-CrashDumps.ps1")
                && !text.Contains("%LOCALAPPDATA%\\CrashDumps"));
            Check("managed report warns that dump collection and privacy are not guaranteed",
                text.Contains("A future dump is not guaranteed") && text.Contains("private data"));
            Check("first-chance ring retains a synthetic exception",
                text.Contains("InvalidOperationException: crash-evidence-marker"));

            Thread[] workers = new Thread[4];
            for (int j = 0; j < workers.Length; j++)
            {
                workers[j] = new Thread(delegate()
                {
                    for (int i = 0; i < 120; i++)
                        try { throw new InvalidOperationException("bounded-ring-marker"); }
                        catch (InvalidOperationException) { }
                });
                workers[j].Start();
            }
            foreach (Thread worker in workers) worker.Join();
            path = CrashWatch.WriteReport(null, null);
            text = path == null ? "" : File.ReadAllText(path);
            Check("concurrent first-chance ring remains bounded at 200 entries",
                text.Contains("LAST 200 FIRST-CHANCE EXCEPTIONS") && text.Contains("bounded-ring-marker"));
            Check("report handles a missing fatal and unknown source",
                text.Contains("where   : ?") && text.Contains("no managed exception"));
        }
        else throw new ArgumentException("unknown mode");
        Console.WriteLine("CrashWatch synthetic: " + passed + " passed / " + failed + " failed");
        Environment.ExitCode = failed == 0 ? 0 : 1;
    }
}
