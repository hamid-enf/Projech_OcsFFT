// Run the existing transport fake-board self-test alongside a selectable
// built-in section. This is not the Windows master self-test.
using System;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Transport;

internal static class TransportSelfTestRunner
{
    private static int Main(string[] args)
    {
        string section = args.Length == 0 ? "Power & machines" : args[0];
        SelfTest.RegisterExternal("Transport/ENF device (fake board)", section, EnfDeviceSelfTest.Run);
        var result = SelfTest.RunAll(Console.WriteLine, section);
        Console.WriteLine("FILTERED " + section + " + FAKE-BOARD TRANSPORT SELF-TEST: " + result.Passed + " passed / "
            + result.Failed + " failed / " + result.SkippedCases + " cases skipped by section filter");
        return result.Failed == 0 ? 0 : 1;
    }
}
