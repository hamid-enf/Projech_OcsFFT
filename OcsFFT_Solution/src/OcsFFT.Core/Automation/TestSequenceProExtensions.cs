// Sequencer extension helpers. Branches retain both the condition and selected run reports.
using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Automation
{
    public sealed class SequenceConditionalResult
    {
        public SequenceReport ConditionReport;
        public bool? BranchTaken;
        public SequenceReport BranchReport;
    }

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
            if (seqs == null) throw new ArgumentNullException("seqs");
            // ISequenceWire provides no transaction isolation: a send from one
            // test could be paired with another test's expect on the same wire.
            if (wire != null && seqs.Length > 1)
                throw new ArgumentException("Parallel sequences cannot share one wire; use independent instrument sessions.", "wire");
            for (int i = 0; i < seqs.Length; i++)
                if (seqs[i] == null) throw new ArgumentException("A sequence is null.", "seqs");
            var tasks = new System.Threading.Tasks.Task<SequenceReport>[seqs.Length];
            for (int i = 0; i < seqs.Length; i++)
            {
                int ii = i;
                tasks[i] = System.Threading.Tasks.Task.Run(() => TestSequenceProMarket.RunPro(seqs[ii], wire));
            }
            return await System.Threading.Tasks.Task.WhenAll(tasks);
        }

        /// <summary>The legacy signature contains no branch body and cannot
        /// execute a branch. Refuse before running, rather than return an empty
        /// passing report. Use RunConditional with explicit branch sequences.</summary>
        public static SequenceReport RunBranch(TestSequence seq, string valueRef, double limit, string op = ">", ISequenceWire wire = null)
        {
            throw new NotSupportedException("RunBranch has no branch body. Use RunConditional with explicit sequences.");
        }

        /// <summary>Run a condition sequence once and select at most one explicit
        /// branch. A failed condition run does not execute either branch. Both
        /// reports remain separate so their sample rates and verdicts stay honest.</summary>
        public static SequenceConditionalResult RunConditional(TestSequence condition, string valueRef,
            double limit, string op, TestSequence whenTrue, TestSequence whenFalse, ISequenceWire wire = null)
        {
            if (condition == null) throw new ArgumentNullException("condition");
            if (string.IsNullOrWhiteSpace(valueRef)) throw new ArgumentException("A measured value name is required.", "valueRef");
            if (double.IsNaN(limit) || double.IsInfinity(limit)) throw new ArgumentOutOfRangeException("limit");
            if (op != ">" && op != "<" && op != "==" && op != ">=" && op != "<=" && op != "!=")
                throw new ArgumentException("Unsupported comparison operator.", "op");

            var result = new SequenceConditionalResult { ConditionReport = condition.Run(wire) };
            if (!result.ConditionReport.Passed) return result;
            bool found = false;
            double value = 0.0;
            foreach (var kv in result.ConditionReport.Values)
                if (kv.Key == valueRef) { found = true; value = kv.Value; }
            if (!found || double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidOperationException("Branch value '" + valueRef + "' is missing or not finite.");
            bool take;
            switch (op)
            {
                case ">": take = value > limit; break;
                case "<": take = value < limit; break;
                case "==": take = value == limit; break;
                case ">=": take = value >= limit; break;
                case "<=": take = value <= limit; break;
                default: take = value != limit; break;
            }
            result.BranchTaken = take;
            TestSequence selected = take ? whenTrue : whenFalse;
            if (selected != null) result.BranchReport = selected.Run(wire);
            return result;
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
