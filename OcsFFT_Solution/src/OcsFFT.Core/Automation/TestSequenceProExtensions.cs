// R120.PRO2 — Sequencer pro extensions: 8G loop, branch, delay with precise timing
using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Automation
{
    public static class TestSequenceProExtensions
    {
        public static SequenceReport RunWithDelay(TestSequence seq, int delayMs, ISequenceWire wire = null)
        {
            if (delayMs > 0) Thread.Sleep(delayMs);
            return TestSequenceProMarket.RunPro(seq, wire);
        }

        public static SequenceReport RunLoop(TestSequence seq, int count, ISequenceWire wire = null)
        {
            SequenceReport last = null;
            for (int i = 0; i < count; i++)
            {
                last = TestSequenceProMarket.RunPro(seq, wire);
                if (!last.Passed && seq.StopOnFail) break;
            }
            return last;
        }

        public static SequenceReport RunBranch(TestSequence seq, string valueRef, double limit, ISequenceWire wire = null)
        {
            // branch: if value > limit, run second half
            var first = new TestSequence { Name = seq.Name + "_branchA", RateHz = seq.RateHz, Samples = seq.Samples };
            // copy first half steps
            int half = seq.Steps.Count / 2;
            for (int i = 0; i < half; i++) first.Steps.Add(seq.Steps[i]);
            var rep = first.Run(wire);
            if (rep.Values.Count > 0 && rep.Values[0].Value > limit)
            {
                var second = new TestSequence { Name = seq.Name + "_branchB", RateHz = seq.RateHz, Samples = seq.Samples };
                for (int i = half; i < seq.Steps.Count; i++) second.Steps.Add(seq.Steps[i]);
                return second.Run(wire);
            }
            return rep;
        }

        public static string ExportProYaml(TestSequence seq)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"name: {seq.Name}");
            sb.AppendLine($"rate: {seq.RateHz}");
            sb.AppendLine($"samples: {seq.Samples}");
            sb.AppendLine("steps:");
            foreach (var s in seq.Steps) sb.AppendLine($"  - {s}: {{}}");
            return sb.ToString();
        }
    }
}
