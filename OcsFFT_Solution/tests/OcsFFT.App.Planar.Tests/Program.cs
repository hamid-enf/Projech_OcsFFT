using System;
using System.Reflection;
using Enf.OcsFFT.Core;

// This invokes the same focused tests registered by the App's Test button.
// It does not instantiate a scope window, exercise the dispatcher lifecycle,
// connect a board, or establish throughput or race-freedom.
internal static class Program
{
    private static readonly string[] Cases =
    {
        "DirectDrainSourceIdentityContract",
        "PlanarTriggerIngressHealth",
        "PlanarTriggerRetentionOverrun",
        "PlanarTriggerRateContract",
        "PlanarAdvancedProjectionAndDecimation",
        "PlanarAutoSynchronizedBlock",
        "PlanarNormalFitProbe",
        "PlanarRollingSynchronizedBlocks",
        "PlanarSegmentedSynchronizedBlocks"
    };

    [STAThread]
    private static int Main()
    {
        Type tests = typeof(Enf.OcsFFT.App.Views.OscilloscopeWindow).Assembly
            .GetType("Enf.OcsFFT.App.NativeChartingTests", true);
        foreach (string name in Cases)
        {
            MethodInfo method = tests.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null || method.ReturnType != typeof(void) || method.GetParameters().Length != 0)
            {
                Console.Error.WriteLine("Missing App planar regression: " + name);
                return 2;
            }
            Action run = (Action)Delegate.CreateDelegate(typeof(Action), method);
            SelfTestHost.RegisterExternal("App planar/" + name, "Oscilloscope", run);
        }
        SelfTestResult result = SelfTestHost.RunAll(Console.WriteLine, "Oscilloscope");
        Console.WriteLine("App planar runner total — Passed: " + result.Passed + " Failed: " + result.Failed);
        return result.Failed == 0 && result.Passed > 0 ? 0 : 1;
    }
}
