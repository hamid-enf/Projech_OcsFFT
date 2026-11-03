// Runs the product's device external test alongside the LA Core section.
// The Framework JSON reader used on Linux is an explicit model, not Windows.
using System;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Transport;
internal static class TransportSelfTest
{
    public static int Main()
    {
        SelfTest.RegisterExternal("ENF Device", "Logic analyzer & decoders", EnfDeviceSelfTest.Run);
        SelfTestResult result = SelfTest.RunAll(Console.WriteLine, "Logic analyzer & decoders");
        Console.WriteLine("TRANSPORT AND LOGIC SECTION: " + result.Passed + "/" + result.Failed
            + ", " + result.SkippedCases + " skipped cases; fake board / Framework reader model");
        return result.Failed == 0 ? 0 : 1;
    }
}
