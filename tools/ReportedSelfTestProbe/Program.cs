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
        else if (args.Length == 2 && args[0] == "--section") filter = args[1];
        else { Console.Error.WriteLine("Usage: ReportedSelfTestProbe [--section <workbench section>]"); return 2; }
        SelfTestResult result = SelfTest.RunAll(Console.WriteLine, filter);
        Console.WriteLine("REPORTED CASES / SECTION: " + result.Passed + " passed / " + result.Failed
            + " failed / " + result.SkippedCases + " skipped cases; Framework reader MODEL, not Windows/master/board");
        return result.Failed == 0 ? 0 : 1;
    }
}
