// Actual SequenceSource/SignalRecipe on synthetic sources; no UI, DAC or board.
using System;
using System.Collections;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

internal static class SequenceSnapshotProbe
{
    private static int pass, fail;
    private static void Check(string name, Func<bool> test)
    {
        bool ok = false;
        try { ok = test(); } catch (Exception ex) { Console.WriteLine("  " + ex.GetType().Name + ": " + ex.Message); }
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) pass++; else fail++;
    }
    private sealed class Ramp : ISampleSource
    {
        public double SampleRateHz { get { return 1000; } }
        public long SamplesEmitted { get; private set; }
        public int Limit = int.MaxValue;
        public void Reset() { SamplesEmitted = 0; }
        public double[] Generate(int count)
        {
            int n = (int)Math.Min(count, Math.Max(0L, (long)Limit - SamplesEmitted));
            var x = new double[n]; for (int i = 0; i < n; i++) x[i] = SamplesEmitted++; return x;
        }
    }
    private sealed class FailSource : ISampleSource
    {
        public double SampleRateHz { get { return 1000; } }
        public long SamplesEmitted { get { return 0; } }
        public void Reset() { }
        public double[] Generate(int count) { throw new InvalidOperationException("should not be selected"); }
    }
    // Different item on successive reads: deterministic validate/copy race.
    private sealed class SwitchingSteps : IList<SequenceStep>
    {
        private readonly SequenceStep first, later;
        public int Reads;
        public SwitchingSteps(SequenceStep a, SequenceStep b) { first = a; later = b; }
        public SequenceStep this[int index] { get { if (index != 0) throw new IndexOutOfRangeException(); return ++Reads == 1 ? first : later; } set { throw new NotSupportedException(); } }
        public int Count { get { return 1; } } public bool IsReadOnly { get { return true; } }
        public int IndexOf(SequenceStep x) { throw new NotSupportedException(); }
        public void Insert(int i, SequenceStep x) { throw new NotSupportedException(); }
        public void RemoveAt(int i) { throw new NotSupportedException(); }
        public void Add(SequenceStep x) { throw new NotSupportedException(); }
        public void Clear() { throw new NotSupportedException(); }
        public bool Contains(SequenceStep x) { throw new NotSupportedException(); }
        public void CopyTo(SequenceStep[] a, int i) { throw new NotSupportedException(); }
        public bool Remove(SequenceStep x) { throw new NotSupportedException(); }
        public IEnumerator<SequenceStep> GetEnumerator() { throw new NotSupportedException(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }
    private static bool Eq(double[] a, params double[] b)
    { if (a == null || a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
    private static bool ThrowsArgument(Action action)
    { try { action(); } catch (ArgumentException) { return true; } return false; }
    private static SequenceSource WithWave(SequenceStep w)
    { return new SequenceSource(1000, new List<SequenceStep> { w, SequenceStep.Wait(1, -1) }); }
    private static bool SnapshotKind()
    {
        var w = SequenceStep.Waveform(new Ramp(), 3, 1); var s = WithWave(w);
        w.Kind = SequenceStep.StepKind.Wait; w.IdleLevel = 99;
        return Eq(s.Generate(4), 0, 1, 2, -1);
    }
    private static bool SnapshotSource()
    {
        var w = SequenceStep.Waveform(new Ramp(), 3, 1); var s = WithWave(w); w.Source = new FailSource();
        return Eq(s.Generate(4), 0, 1, 2, -1);
    }
    private static bool SnapshotWaveDuration()
    {
        var w = SequenceStep.Waveform(new Ramp(), 3, 1); var s = WithWave(w); w.Samples = 1;
        return Eq(s.Generate(4), 0, 1, 2, -1);
    }
    private static bool SnapshotWaveRepeats()
    {
        var w = SequenceStep.Waveform(new Ramp(), 3, 2); var s = WithWave(w); w.Repeats = 1;
        return Eq(s.Generate(7), 0, 1, 2, 3, 4, 5, -1);
    }
    private static bool SnapshotWaitDuration()
    {
        var w = SequenceStep.Wait(3, -1); var s = new SequenceSource(1000, new List<SequenceStep> { w, SequenceStep.Wait(1, 4) }); w.Samples = 1;
        return Eq(s.Generate(4), -1, -1, -1, 4);
    }
    private static bool SnapshotWaitRepeats()
    {
        var w = SequenceStep.Wait(2, -1); w.Repeats = 2;
        var s = new SequenceSource(1000, new List<SequenceStep> { w, SequenceStep.Wait(1, 4) }); w.Repeats = 1;
        return Eq(s.Generate(5), -1, -1, -1, -1, 4);
    }
    private static bool SnapshotWaitLevel()
    {
        var w = SequenceStep.Wait(3, -1); var s = new SequenceSource(1000, new List<SequenceStep> { w, SequenceStep.Wait(1, 4) }); w.IdleLevel = double.NaN;
        return Eq(s.Generate(4), -1, -1, -1, 4);
    }
    private static bool SnapshotJump(bool target)
    {
        var j = SequenceStep.Jump(0, 1);
        var s = new SequenceSource(1000, new List<SequenceStep> { SequenceStep.Wait(1, 1), j, SequenceStep.Wait(1, 2) });
        if (target) j.TargetIndex = 2; else j.JumpTimes = 0;
        return Eq(s.Generate(3), 1, 1, 2);
    }
    private static bool SnapshotFlag(bool sync)
    {
        var w = SequenceStep.Wait(1, 1); w.SyncFlag = true; w.MarkerFlag = true;
        var s = new SequenceSource(1000, new List<SequenceStep> { w, SequenceStep.Wait(1, 2) });
        if (sync) w.SyncFlag = false; else w.MarkerFlag = false;
        return s.CurrentSync && s.CurrentMarker;
    }
    private static bool SnapshotReset()
    {
        var w = SequenceStep.Waveform(new Ramp(), 3, 1); var s = WithWave(w); s.Generate(1);
        w.Samples = 1; w.Source = new FailSource(); s.Reset(); return Eq(s.Generate(4), 0, 1, 2, -1);
    }
    private static bool SnapshotAndValidateOnce()
    {
        var steps = new SwitchingSteps(SequenceStep.Wait(1, 7), SequenceStep.Wait(1, double.NaN));
        var s = new SequenceSource(1000, steps);
        return steps.Reads == 1 && Eq(s.Generate(2), 7, 7);
    }
    private static bool UnknownStep()
    {
        var step = SequenceStep.Jump(0, 0); step.Kind = (SequenceStep.StepKind)42;
        return ThrowsArgument(() => new SequenceSource(1000, new List<SequenceStep> { step }));
    }
    private static bool UnknownAdvance()
    { return ThrowsArgument(() => new SequenceSource(1000, new List<SequenceStep> { SequenceStep.Wait(1, 0) }, (SequenceAdvanceMode)42)); }
    private static bool BadWait(double idle)
    { return ThrowsArgument(() => new SequenceSource(1000, new List<SequenceStep> { SequenceStep.Wait(1, idle) })); }
    private static SignalRecipe BurstRecipe(double idle)
    {
        return new SignalRecipe { Kind = SignalRecipeKind.Burst, SampleRateHz = 1000,
            BurstDurationSec = .003, BurstPeriodSec = .005, BurstCount = 1, BurstIdleLevel = idle,
            Modulator = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = 1000, DcOffset = 1 } };
    }
    private static bool RecipeRefuses(SignalRecipe recipe, string diagnostic)
    {
        string error = recipe.Validate(); if (error == null || !error.ToLowerInvariant().Contains(diagnostic)) return false;
        try { SignalFactory.Create(recipe); } catch (InvalidOperationException) { return true; } return false;
    }
    private static bool BadBurst(double idle)
    { return ThrowsArgument(() => SequenceSource.Burst(new Ramp(), 2, 2, 1, idle)) && RecipeRefuses(BurstRecipe(idle), "idle"); }
    private static bool BadRecipeAdvance()
    {
        var r = new SignalRecipe { Kind = SignalRecipeKind.Sequence, SampleRateHz = 1000, SeqAdvanceMode = (SequenceAdvanceMode)42 };
        r.Steps.Add(new SequenceStepRecipe { Recipe = new SignalRecipe { SampleRateHz = 1000 }, DurationSec = .002 });
        return RecipeRefuses(r, "advance");
    }
    private static bool SharedSourceAndUnusedField()
    {
        var ramp = new Ramp(); var w = SequenceStep.Waveform(ramp, 3, 1); w.IdleLevel = double.NaN;
        var s = WithWave(w); ramp.Limit = 1; return Eq(s.Generate(3), 0, -1, 0);
    }
    private static bool TriggerStillWorks()
    {
        var s = new SequenceSource(1000, new List<SequenceStep> { SequenceStep.Wait(1, 3), SequenceStep.Wait(1, 4) }, SequenceAdvanceMode.Trigger);
        if (!Eq(s.Generate(3), 3, 3, 3) || !s.WaitingForTrigger) return false;
        s.SoftwareTrigger(); return Eq(s.Generate(2), 4, 4) && s.WaitingForTrigger;
    }
    private static int Main()
    {
        Check("kind remains the validated waveform", SnapshotKind);
        Check("waveform source reference is snapshotted", SnapshotSource);
        Check("waveform duration remains the validated value", SnapshotWaveDuration);
        Check("waveform repeat count remains the validated value", SnapshotWaveRepeats);
        Check("wait duration remains the validated value", SnapshotWaitDuration);
        Check("wait repeat count remains the validated value", SnapshotWaitRepeats);
        Check("wait idle level remains the validated value", SnapshotWaitLevel);
        Check("jump target remains the validated value", () => SnapshotJump(true));
        Check("jump count remains the validated value", () => SnapshotJump(false));
        Check("sync flag remains the validated value", () => SnapshotFlag(true));
        Check("marker flag remains the validated value", () => SnapshotFlag(false));
        Check("reset reuses the captured step definition", SnapshotReset);
        Check("validate and use the same single captured list item", SnapshotAndValidateOnce);
        Check("unknown step kind is refused", UnknownStep);
        Check("unknown advance mode is refused", UnknownAdvance);
        Check("wait NaN is refused", () => BadWait(double.NaN));
        Check("wait positive infinity is refused", () => BadWait(double.PositiveInfinity));
        Check("wait negative infinity is refused", () => BadWait(double.NegativeInfinity));
        Check("burst NaN idle is refused at engine and recipe boundary", () => BadBurst(double.NaN));
        Check("burst positive infinity idle is refused at engine and recipe boundary", () => BadBurst(double.PositiveInfinity));
        Check("burst negative infinity idle is refused at engine and recipe boundary", () => BadBurst(double.NegativeInfinity));
        Check("unknown recipe advance mode is diagnosed before factory", BadRecipeAdvance);
        Check("source remains shared and unused idle field is ignored", SharedSourceAndUnusedField);
        Check("trigger hold and release keep their valid behavior", TriggerStillWorks);
        Console.WriteLine("SEQUENCE SNAPSHOT: " + pass + " passed / " + fail + " failed; synthetic only");
        return fail == 0 ? 0 : 1;
    }
}
