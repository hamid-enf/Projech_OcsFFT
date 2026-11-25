// Runs the exact product self-test cases named in the user's Windows report.
// A synthetic System.Web.Extensions assembly models key Framework reader
// behavior; this executable is not the Windows or complete master self-test.
using System;
using System.Reflection;
using Enf.OcsFFT.Core;
internal static class ReportedSelfTestProbe
{
    public static int Main(string[] args)
    {
        string filter;
        if (args.Length == 0)
        {
            foreach (string name in new[] { "ScopeExportTests", "LockMeterTests", "SpiTests", "AccuracyTests" })
            {
                string captured = name;
                Type type = typeof(SelfTest).Assembly.GetType("Enf.OcsFFT.Core." + captured, true);
                MethodInfo run = type.GetMethod("Run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (run == null) throw new Exception("Missing production test " + captured);
                SelfTest.RegisterExternal("Windows report " + captured, "Power & machines", delegate {
                    try { run.Invoke(null, null); }
                    catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
                });
            }
            filter = "Power & machines";
        }
        else if (args.Length == 1 && args[0] == "--master") filter = null;
        else if (args.Length == 2 && args[0] == "--section") filter = args[1];
        else if (args.Length == 4 && args[0] == "--section" && args[2] == "--extra-class")
        {
            filter = args[1];
            // Reuse the product's case via reflection while avoiding the
            // unrelated Linux-incompatible SCPI/TCP case in Platform.
            string name = args[3];
            Type type = typeof(SelfTest).Assembly.GetType("Enf.OcsFFT.Core." + name, true);
            MethodInfo run = type.GetMethod("Run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (run == null) throw new Exception("Missing production test " + name);
            SelfTest.RegisterExternal("Synthetic isolated " + name, filter, delegate {
                try { run.Invoke(null, null); }
                catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
            });
        }
        else { Console.Error.WriteLine("Usage: ReportedSelfTestProbe [--master | --section <section> [--extra-class <case>]]"); return 2; }
        SelfTestResult result = SelfTest.RunAll(Console.WriteLine, filter);
        Console.WriteLine("REPORTED CASES / SECTION: " + result.Passed + " passed / " + result.Failed
            + " failed / " + result.SkippedCases + " skipped cases; Framework reader MODEL, not Windows/board");
        return result.Failed == 0 ? 0 : 1;
    }
}
