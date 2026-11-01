// Run the real internal SetupHoldTests through the public filtered runner.
// Power & machines runs too; this is NOT the full master self-test.
using System;
using System.Reflection;
using Enf.OcsFFT.Core;
internal static class RunBuiltinSetupHold
{
    public static int Main()
    {
        Type cases = typeof(SelfTest).Assembly.GetType("Enf.OcsFFT.Core.SetupHoldTests", true);
        MethodInfo run = cases.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        if (run == null) throw new Exception("SetupHoldTests.Run is missing");
        SelfTest.RegisterExternal("Setup/hold focused builtin", "Power & machines", delegate { run.Invoke(null, null); });
        SelfTestResult result = SelfTest.RunAll(Console.WriteLine, "Power & machines");
        Console.WriteLine("FILTERED POWER + BUILTIN SETUP/HOLD: " + result.Passed + " passed / " + result.Failed
            + " failed / " + result.SkippedCases + " skipped cases; not master or Windows");
        return result.Failed == 0 ? 0 : 1;
    }
}
