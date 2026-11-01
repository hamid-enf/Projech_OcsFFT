// Run three unchanged production self-test classes through the filtered public
// self-test runner. Power & machines also runs. Not master, Windows or hardware.
using System;
using System.Reflection;
using Enf.OcsFFT.Core;
internal static class RunBuiltinTrigger
{
    public static int Main()
    {
        foreach (string name in new[] { "WaveformRulesTests", "ScopeTriggerTests", "TriggerProofTests" })
        {
            Type type = typeof(SelfTest).Assembly.GetType("Enf.OcsFFT.Core." + name, true);
            MethodInfo run = type.GetMethod("Run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (run == null) throw new Exception(name + ".Run is missing");
            SelfTest.RegisterExternal("Focused " + name, "Power & machines", delegate { run.Invoke(null, null); });
        }
        SelfTestResult result = SelfTest.RunAll(Console.WriteLine, "Power & machines");
        Console.WriteLine("FILTERED POWER + BUILTIN TRIGGERS: " + result.Passed + " passed / " + result.Failed
            + " failed / " + result.SkippedCases + " skipped cases; not master or Windows");
        return result.Failed == 0 ? 0 : 1;
    }
}
