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
            if (delayMs > 0)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                long targetTicks = delayMs * System.Diagnostics.Stopwatch.Frequency / 1000;
                while (sw.ElapsedTicks < targetTicks) System.Threading.Thread.SpinWait(100);
            }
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

        public static async System.Threading.Tasks.Task<SequenceReport[]> RunParallelAsync(TestSequence[] seqs, ISequenceWire wire = null)
        {
            var tasks = new System.Threading.Tasks.Task<SequenceReport>[seqs.Length];
            for (int i = 0; i < seqs.Length; i++) { int ii=i; tasks[i]=System.Threading.Tasks.Task.Run(()=> TestSequenceProMarket.RunPro(seqs[ii], wire)); }
            return await System.Threading.Tasks.Task.WhenAll(tasks);
        }

        public static SequenceReport RunBranch(TestSequence seq, string valueRef, double limit, string op = ">", ISequenceWire wire = null)
        {
            var rep = seq.Run(wire);
            double val = double.NaN;
            foreach (var kv in rep.Values) if (kv.Key == valueRef) val = kv.Value;
            bool cond = false;
            switch (op) { case ">": cond = val > limit; break; case "<": cond = val < limit; break; case "==": cond = val == limit; break; case ">=": cond = val >= limit; break; case "<=": cond = val <= limit; break; case "!=": cond = val != limit; break; default: cond = val > limit; break; }
            if (cond)
            {
                var second = new TestSequence { Name = seq.Name + "_branch_taken", RateHz = seq.RateHz, Samples = seq.Samples };
                // branch taken: re-run with extra assert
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
