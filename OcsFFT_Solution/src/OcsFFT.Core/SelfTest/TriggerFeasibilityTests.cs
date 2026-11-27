using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class TriggerFeasibilityTests
    {
        public static void Run()
        {
            double[] sine = new double[256];
            for (int i = 0; i < sine.Length; i++)
                sine[i] = Math.Sin(2.0 * Math.PI * i / 32.0);

            string high = TriggerFeasibility.Diagnose(
                sine, 1000000.0, 0, 2.5, 0.0, 0.0, 0.05, 0.0, 0.0, 0, 1);
            SelfTestHost.Check(high != null && high.IndexOf("above", StringComparison.OrdinalIgnoreCase) >= 0,
                "TriggerFeasibility: level above signal peak is diagnosed");

            string ok = TriggerFeasibility.Diagnose(
                sine, 1000000.0, 0, 0.2, 0.0, 0.0, 0.05, 0.0, 0.0, 0, 1);
            SelfTestHost.Check(ok == null,
                "TriggerFeasibility: reachable edge level returns null");

            string glitch = TriggerFeasibility.Diagnose(
                sine, 1000000.0, 4, 0.0, 0.0, 0.0, 0.0, 0.0, 2e-7, 0, 1);
            SelfTestHost.Check(glitch != null && glitch.IndexOf("sample period", StringComparison.OrdinalIgnoreCase) >= 0,
                "TriggerFeasibility: glitch narrower than 1/fs is diagnosed");

            string sameCh = TriggerFeasibility.Diagnose(
                sine, 1000000.0, 11, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0, 0, sine, 0.0);
            SelfTestHost.Check(sameCh != null && sameCh.IndexOf("distinct", StringComparison.OrdinalIgnoreCase) >= 0,
                "TriggerFeasibility: Setup&Hold same clock/data channel is diagnosed");
        }
    }
}
