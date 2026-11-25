// Compiled worker method and job model are extracted verbatim from the App.
// These are fake job inputs, not WPF controls or physical grid evidence.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

internal static class MathChainFixture
{
    // JOB_CLASS
    // UNIT_METHOD
    // WORKER_METHOD

    private static int passed, failed;
    private static void Check(string text, bool ok)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + text);
        if (ok) passed++; else failed++;
    }
    private static MathEvalJob Job(int index, MsoMathOp op, int mathA = -1, int mathB = -1)
    {
        return new MathEvalJob {
            MathIndex = index, Op = op, AMathIndex = mathA, BMathIndex = mathB,
            NeedsB = op != MsoMathOp.Derivative && op != MsoMathOp.DerivativePerSecond
                && op != MsoMathOp.IntegralAc && op != MsoMathOp.IntegralSeconds,
            VecA = mathA < 0 ? new[] { 1.0, 2.0, 3.0, 4.0 } : null,
            VecB = mathB < 0 ? new[] { 1.0, 1.0, 1.0, 1.0 } : null
        };
    }
    public static int Main()
    {
        var stage0 = Job(0, MsoMathOp.Add);
        stage0.ANote = "source A resampled 2 to 4; sample repetition";
        var stage1 = Job(1, MsoMathOp.Add, 0);
        var stage2 = Job(2, MsoMathOp.IntegralSeconds, 1);
        var stage3 = Job(3, MsoMathOp.Add, 1);
        var stage4 = Job(4, MsoMathOp.DerivativePerSecond, 3);
        var stages = new[] { stage0, stage1, stage2, stage3, stage4 };
        EvaluateMathJobs(stages, 4.0, 4);
        Check("ordinary math can show inherited foreign-grid provenance",
            stage1.Output != null && stage1.ANote != null && stage1.ANote.Contains("resampled"));
        Check("calculus refuses grandparent's resampled source A",
            stage2.Output == null && stage2.Refusal != null && stage2.Refusal.Contains("native source grid"));
        Check("a sibling math stage inherits source provenance transitively",
            stage3.Output != null && stage3.ANote != null && stage3.ANote.Contains("resampled"));
        Check("derivative refuses deeply inherited resampled source A",
            stage4.Output == null && stage4.Refusal != null && stage4.Refusal.Contains("native source grid"));
        var bOnly = Job(0, MsoMathOp.Add); bOnly.BNote = "source B resampled 2 to 4";
        var down = Job(1, MsoMathOp.IntegralSeconds, 0);
        EvaluateMathJobs(new[] { bOnly, down }, 4.0, 4);
        Check("source B provenance also prevents downstream false integral",
            bOnly.Output != null && down.Output == null && down.ANote.Contains("source B"));
        var native = Job(0, MsoMathOp.Add);
        var nativeDiff = Job(1, MsoMathOp.DerivativePerSecond, 0);
        EvaluateMathJobs(new[] { native, nativeDiff }, 4.0, 4);
        Check("native source math remains available for calculus",
            native.Output != null && nativeDiff.Output != null && nativeDiff.Refusal == null);
        Console.WriteLine("MSO MATH CHAIN: " + passed + " passed / " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
