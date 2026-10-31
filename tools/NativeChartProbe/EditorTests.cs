// Synthetic editor table selection. The randomized oracle scans independently.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void EditorTests()
    {
        var trace = new NativeTrace(new[] { 0.0, .2, .5, .8, 1.0 },
            new[] { -.3, .2, double.NaN, .4, 1.0 },
            new[] { false, false, false, true, false }, NativeTraceMode.Analog);
        var table = new NativeEditorSnapshot(trace);
        int index;
        Check(ReferenceEquals(table.Trace, trace) && trace.BreakBefore(3), "editor owns immutable trace and retains explicit seam");
        Check(Throws(delegate { new NativeEditorSnapshot(null); })
            && Throws(delegate { new NativeEditorSnapshot(ChartLabSamples.DigitalClean()); })
            && Throws(delegate { new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, 1.0 }, new[] { -1.01, 0.0 }, null, NativeTraceMode.Analog)); })
            && Throws(delegate { new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.01 }, null, NativeTraceMode.Analog)); }),
            "editor accepts only bounded analog tables");
        Check(table.TryNearest(0, 0, out index) && index == 0
            && table.TryNearest(1, 0, out index) && index == 4
            && table.TryNearest(.1, .1, out index) && index == 0
            && table.TryNearest(.8, 0, out index) && index == 3,
            "editor selects endpoints, lower tie and finite sample at seam");
        Check(!table.TryNearest(.5, 10, out index) && index == -1
            && !table.TryNearest(.49, 10, out index) && index == -1
            && !table.TryNearest(-.01, 10, out index) && index == -1
            && !table.TryNearest(1.01, 10, out index) && index == -1
            && !table.TryNearest(.25, .01, out index) && index == -1,
            "editor selection does not skip nearest gap, exceed radius or extend table");
        Check(!table.TryNearest(double.NaN, 1, out index) && index == -1
            && !table.TryNearest(.2, double.PositiveInfinity, out index) && index == -1
            && !table.TryNearest(.2, -1, out index) && index == -1,
            "editor selection refuses invalid coordinate and radius");
        NativeTrace fixture = ChartLabSamples.EditorTable();
        Check(fixture.Count == 257 && fixture.XAt(0) == 0 && fixture.XAt(256) == 1
            && double.IsNaN(fixture.YAt(114)) && double.IsNaN(fixture.YAt(124))
            && NativeTrace.IsFinite(fixture.YAt(113)) && NativeTrace.IsFinite(fixture.YAt(125))
            && fixture.BreakBefore(188), "editor fixture makes gap and seam explicit");
        var random = new Random(34710); int mismatches = 0;
        for (int trial = 0; trial < 4000; trial++)
        {
            double time = random.NextDouble() * 1.4 - .2, radius = random.NextDouble() * .2;
            int expected = -1; double best = double.PositiveInfinity;
            if (time >= fixture.XAt(0) && time <= fixture.XAt(fixture.Count - 1))
            {
                for (int i = 0; i < fixture.Count; i++)
                {
                    double distance = Math.Abs(time - fixture.XAt(i));
                    if (distance < best) { best = distance; expected = i; }
                }
                if (best > radius || !NativeTrace.IsFinite(fixture.YAt(expected))) expected = -1;
            }
            bool found = new NativeEditorSnapshot(fixture).TryNearest(time, radius, out index);
            if (found != (expected >= 0) || index != expected) mismatches++;
        }
        Check(mismatches == 0, "editor nearest-time oracle scans 4000 positions");
        Console.WriteLine("Editor selection oracle: 4000 positions, " + mismatches + " mismatches.");
        EditorPaintTests();
        EditorHistoryTests();
        EditorTransformTests();
        EditorBaselineTests();
    }

    private static void EditorPaintTests()
    {
        var x = new[] { 0.0, .1, .4, .7, 1.0 };
        var y = new[] { .1, .2, .3, .4, .5 };
        var source = new NativeEditorSnapshot(new NativeTrace(x, y, null, NativeTraceMode.Analog));
        x[1] = 99; y[2] = 99;
        NativeEditorSnapshot next;
        Check(source.TryPaintSegment(0, -.8, 3, .6, out next) && !ReferenceEquals(source, next)
            && Near(next.Trace.YAt(0), -.8) && Near(next.Trace.YAt(1), -.6)
            && Near(next.Trace.YAt(2), 0) && Near(next.Trace.YAt(3), .6)
            && Near(next.Trace.YAt(4), .5) && Near(source.Trace.YAt(2), .3),
            "editor paints by actual sample time without changing original snapshot");
        NativeEditorSnapshot reverse;
        Check(source.TryPaintSegment(3, .6, 0, -.8, out reverse)
            && Near(reverse.Trace.YAt(1), next.Trace.YAt(1)) && Near(reverse.Trace.YAt(2), next.Trace.YAt(2)),
            "editor reverse drag produces the same time-weighted values");
        Check(source.TryPaintSegment(2, -.1, 2, .25, out next) && Near(next.Trace.YAt(2), .25)
            && Near(next.Trace.YAt(1), .2), "editor same-index paint applies only the latest value");
        Check(source.TryPaintSegment(2, .3, 2, .3, out next) && ReferenceEquals(next, source),
            "editor no-op paint returns the original immutable snapshot");
        Check(!source.TryPaintSegment(-1, 0, 2, 0, out next) && ReferenceEquals(next, source)
            && !source.TryPaintSegment(0, 0, 5, 0, out next) && ReferenceEquals(next, source)
            && !source.TryPaintSegment(0, double.NaN, 2, 0, out next)
            && !source.TryPaintSegment(0, 0, 2, double.PositiveInfinity, out next)
            && !source.TryPaintSegment(0, -1.01, 2, 0, out next)
            && !source.TryPaintSegment(0, 0, 2, 1.01, out next),
            "editor refuses invalid indices and authoring values without clipping");
        var barrier = new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, .2, .4, .6, .8, 1.0 },
            new[] { 0.0, .1, double.NaN, .3, .4, .5 }, new[] { false, false, false, false, true, false }, NativeTraceMode.Analog));
        Check(!barrier.TryPaintSegment(1, -.2, 3, .7, out next) && ReferenceEquals(next, barrier)
            && !barrier.TryPaintSegment(3, -.2, 1, .7, out next) && ReferenceEquals(next, barrier)
            && !barrier.TryPaintSegment(3, -.2, 4, .7, out next) && ReferenceEquals(next, barrier)
            && !barrier.TryPaintSegment(4, -.2, 3, .7, out next) && ReferenceEquals(next, barrier),
            "editor refuses complete segments crossing gap or seam in either direction");
        Check(barrier.TryPaintSegment(4, -.7, 5, .7, out next) && next.Trace.BreakBefore(4)
            && double.IsNaN(next.Trace.YAt(2)) && Near(next.Trace.YAt(3), .3),
            "editor can paint after a seam while retaining all gaps and markers");
        var rng = new Random(34810); int bad = 0;
        // Oracle calculates the line from the lower and higher time independently.
        for (int trial = 0; trial < 2000; trial++)
        {
            int a = rng.Next(source.Trace.Count), b = rng.Next(source.Trace.Count);
            double va = rng.NextDouble() * 2 - 1, vb = rng.NextDouble() * 2 - 1;
            if (!source.TryPaintSegment(a, va, b, vb, out next)) { bad++; continue; }
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            for (int i = 0; i < source.Trace.Count; i++)
            {
                double expected = source.Trace.YAt(i);
                if (i >= lo && i <= hi)
                {
                    if (lo == hi) expected = vb;
                    else
                    {
                        double lower = a < b ? va : vb, upper = a < b ? vb : va;
                        double f = (source.Trace.XAt(i) - source.Trace.XAt(lo)) / (source.Trace.XAt(hi) - source.Trace.XAt(lo));
                        expected = lower + f * (upper - lower);
                    }
                }
                if (Math.Abs(next.Trace.YAt(i) - expected) > 1e-12 || next.Trace.XAt(i) != source.Trace.XAt(i)
                    || next.Trace.BreakBefore(i) != source.Trace.BreakBefore(i)) bad++;
            }
        }
        Check(bad == 0, "editor paint oracle checks 2000 irregular-time segments");
        Console.WriteLine("Editor paint oracle: 2000 segments, " + bad + " mismatches.");
    }

    private static void EditorHistoryTests()
    {
        var x = new[] { 0.0, .2, .4, .6, .8, 1.0 };
        var values = new[] { .1, .2, double.NaN, .3, .4, .5 };
        var breaks = new[] { false, false, false, false, true, false };
        var initial = new NativeEditorSnapshot(new NativeTrace(x, values, breaks, NativeTraceMode.Analog));
        var empty = new NativeEditorHistory(initial);
        Check(Throws(delegate { new NativeEditorHistory(null); }) && Throws(delegate { empty.Commit(null); })
            && !empty.CanUndo && !empty.CanRedo
            && ReferenceEquals(empty.Undo(), empty) && ReferenceEquals(empty.Redo(), empty)
            && empty.UndoDepth == 0 && empty.RedoDepth == 0,
            "editor history validates initial snapshot and has safe empty boundaries");
        NativeEditorSnapshot first, second, third;
        initial.TryPaintSegment(0, -.5, 1, .5, out first);
        first.TryPaintSegment(4, -.8, 5, .8, out second);
        first.TryPaintSegment(0, .7, 1, .2, out third);
        var h = empty.Commit(first).Commit(second);
        var undo = h.Undo(); var redo = undo.Redo();
        Check(h.UndoDepth == 2 && h.RedoDepth == 0 && ReferenceEquals(h.Current, second)
            && ReferenceEquals(undo.Current, first) && undo.UndoDepth == 1 && undo.RedoDepth == 1
            && ReferenceEquals(redo.Current, second) && redo.UndoDepth == 2 && redo.RedoDepth == 0,
            "editor undo and redo restore before and after snapshots, not the same prior snapshot");
        Check(ReferenceEquals(h.Undo().Undo().Current, initial) && ReferenceEquals(empty.Current, initial)
            && ReferenceEquals(h.Baseline, initial) && ReferenceEquals(undo.Baseline, initial),
            "history and baseline remain immutable when another history is traversed");
        Check(ReferenceEquals(undo.Commit(first), undo) && undo.Commit(first).CanRedo
            && ReferenceEquals(undo.Commit(new NativeEditorSnapshot(new NativeTrace(x, new[] { -.5, .5, double.NaN, .3, .4, .5 }, breaks, NativeTraceMode.Analog))), undo),
            "committing identical values preserves the existing redo future");
        var branched = undo.Commit(third);
        Check(!branched.CanRedo && branched.RedoDepth == 0 && branched.UndoDepth == 2
            && ReferenceEquals(branched.Undo().Current, first) && ReferenceEquals(branched.Redo(), branched)
            && ReferenceEquals(h.Current, second), "new stroke after undo discards only the new branch future");
        var changedX = new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, .21, .4, .6, .8, 1.0 }, values, breaks, NativeTraceMode.Analog));
        var filledGap = new NativeEditorSnapshot(new NativeTrace(x, new[] { .1, .2, 0.0, .3, .4, .5 }, breaks, NativeTraceMode.Analog));
        var addedGap = new NativeEditorSnapshot(new NativeTrace(x, new[] { .1, double.NaN, double.NaN, .3, .4, .5 }, breaks, NativeTraceMode.Analog));
        var movedSeam = new NativeEditorSnapshot(new NativeTrace(x, values, new bool[x.Length], NativeTraceMode.Analog));
        var changedGap = new NativeEditorSnapshot(new NativeTrace(x, new[] { .1, .2, double.PositiveInfinity, .3, .4, .5 }, breaks, NativeTraceMode.Analog));
        var fewer = new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, 1.0 }, new[] { .1, .5 }, null, NativeTraceMode.Analog));
        Check(Throws(delegate { empty.Commit(changedX); }) && Throws(delegate { empty.Commit(filledGap); })
            && Throws(delegate { empty.Commit(addedGap); }) && Throws(delegate { empty.Commit(movedSeam); })
            && Throws(delegate { empty.Commit(changedGap); }) && Throws(delegate { empty.Commit(fewer); })
            && ReferenceEquals(empty.Current, initial),
            "history refuses changed time grid, finite/gap bits, seam or table length before publication");
        var capped = empty; NativeEditorSnapshot next;
        for (int i = 1; i <= 25; i++)
        {
            capped.Current.TryPaintSegment(0, i / 100.0, 0, i / 100.0, out next);
            capped = capped.Commit(next);
        }
        Check(capped.UndoDepth == 16 && capped.RedoDepth == 0 && ReferenceEquals(capped.Baseline, initial)
            && Near(capped.Current.Trace.YAt(0), .25), "history caps at 16 undo steps while retaining separate initial baseline");
        for (int i = 0; i < 16; i++) capped = capped.Undo();
        Check(!capped.CanUndo && capped.RedoDepth == 16 && Near(capped.Current.Trace.YAt(0), .09)
            && ReferenceEquals(capped.Baseline, initial), "eviction drops oldest undo state without changing baseline");
        for (int i = 0; i < 16; i++) capped = capped.Redo();
        Check(!capped.CanRedo && capped.UndoDepth == 16 && Near(capped.Current.Trace.YAt(0), .25),
            "all retained states redo in order after capped undo");
        var rng = new Random(34910); var model = new System.Collections.Generic.List<double>();
        model.Add(initial.Trace.YAt(0)); int at = 0, mismatch = 0; var actual = empty;
        for (int op = 0; op < 5000; op++)
        {
            int action = rng.Next(4);
            if (action == 0) { if (at > 0) at--; actual = actual.Undo(); }
            else if (action == 1) { if (at + 1 < model.Count) at++; actual = actual.Redo(); }
            else if (action == 2) { actual = actual.Commit(actual.Current); }
            else
            {
                double v = (rng.Next(2001) - 1000) / 1000.0;
                actual.Current.TryPaintSegment(0, v, 0, v, out next);
                if (v != model[at])
                {
                    model.RemoveRange(at + 1, model.Count - at - 1);
                    model.Add(v); at++;
                    if (model.Count > 17) { model.RemoveAt(0); at--; }
                }
                actual = actual.Commit(next);
            }
            if (!Near(actual.Current.Trace.YAt(0), model[at]) || actual.UndoDepth != at
                || actual.RedoDepth != model.Count - at - 1 || !ReferenceEquals(actual.Baseline, initial)) mismatch++;
        }
        Check(mismatch == 0, "editor history independent list oracle checks 5000 edit/undo/redo actions");
        Console.WriteLine("Editor history oracle: 5000 actions, " + mismatch + " mismatches.");
    }

    private static void EditorTransformTests()
    {
        var identity = NativeEditorTransform.Identity;
        var transform = new NativeEditorTransform(.5, .1, true);
        double raw;
        Check(Throws(delegate { new NativeEditorTransform(0, 0, false); })
            && Throws(delegate { new NativeEditorTransform(.124, 0, false); })
            && Throws(delegate { new NativeEditorTransform(2.01, 0, false); })
            && Throws(delegate { new NativeEditorTransform(double.NaN, 0, false); })
            && Throws(delegate { new NativeEditorTransform(1, double.PositiveInfinity, false); })
            && Throws(delegate { new NativeEditorTransform(1, 2.01, false); }),
            "editor transform refuses zero, extreme and nonfinite inputs");
        Check(Near(identity.ToDisplay(.4), .4) && Near(transform.ToDisplay(.6), -.2)
            && transform.TryToStored(-.2, out raw) && Near(raw, .6)
            && transform.TryToStored(.35, out raw) && Near(raw, -.5),
            "editor display uses signed scale plus unflipped offset and correct inverse");
        double lower = Math.Min(transform.ToDisplay(-1), transform.ToDisplay(1));
        double upper = Math.Max(transform.ToDisplay(-1), transform.ToDisplay(1));
        Check(transform.TryToStored(lower, out raw) && Near(raw, 1)
            && transform.TryToStored(upper, out raw) && Near(raw, -1)
            && !transform.TryToStored(lower - 1e-9, out raw) && double.IsNaN(raw)
            && !transform.TryToStored(upper + 1e-9, out raw) && double.IsNaN(raw)
            && !transform.TryToStored(double.NaN, out raw) && double.IsNaN(raw)
            && Throws(delegate { transform.ToDisplay(double.NaN); })
            && Throws(delegate { transform.ToDisplay(1.001); }),
            "inverse accepts exact transformed endpoints but refuses values outside instead of clipping");
        var snapshot = new NativeEditorSnapshot(ChartLabSamples.EditorTable());
        var shown = transform.DisplayTrace(snapshot);
        bool preserved = shown.Count == snapshot.Trace.Count;
        for (int i = 0; i < shown.Count; i++)
        {
            double before = snapshot.Trace.YAt(i), after = shown.YAt(i);
            preserved &= shown.XAt(i) == snapshot.Trace.XAt(i) && shown.BreakBefore(i) == snapshot.Trace.BreakBefore(i);
            if (NativeTrace.IsFinite(before)) preserved &= Near(after, -0.5 * before + .1);
            else preserved &= BitConverter.DoubleToInt64Bits(before) == BitConverter.DoubleToInt64Bits(after);
        }
        Check(preserved && double.IsNaN(shown.YAt(118)) && shown.BreakBefore(188)
            && !ReferenceEquals(shown, snapshot.Trace) && Throws(delegate { transform.DisplayTrace(null); }),
            "display projection copies the table, retaining gap bits and seams without modifying raw snapshot");
        Check(identity.SameAs(new NativeEditorTransform(1, 0, false)) && !identity.SameAs(transform)
            && !identity.SameAs(null), "transform equality compares scale, offset and inversion");
        var rng = new Random(35010); int bad = 0;
        for (int trial = 0; trial < 6000; trial++)
        {
            double scale = .125 + rng.NextDouble() * 1.875, offset = rng.NextDouble() * 4 - 2;
            bool invert = rng.Next(2) == 0; double input = rng.NextDouble() * 2 - 1;
            var t = new NativeEditorTransform(scale, offset, invert);
            double expected = (invert ? -1.0 : 1.0) * scale * input + offset;
            if (Math.Abs(t.ToDisplay(input) - expected) > 1e-14 || !t.TryToStored(expected, out raw)
                || Math.Abs(raw - input) > 1e-12) bad++;
            double lo = Math.Min(t.ToDisplay(-1), t.ToDisplay(1)), hi = Math.Max(t.ToDisplay(-1), t.ToDisplay(1));
            if (!t.TryToStored(lo, out raw) || Math.Abs(Math.Abs(raw) - 1) > 1e-12
                || !t.TryToStored(hi, out raw) || Math.Abs(Math.Abs(raw) - 1) > 1e-12
                || t.TryToStored(lo - 1e-8, out raw) || t.TryToStored(hi + 1e-8, out raw)) bad++;
        }
        Check(bad == 0, "editor transform oracle checks 6000 affine and inverse cases");
        Console.WriteLine("Editor transform oracle: 6000 cases, " + bad + " mismatches.");
    }

    private static void EditorBaselineTests()
    {
        var baseline = new NativeEditorSnapshot(ChartLabSamples.EditorTable());
        var history = new NativeEditorHistory(baseline); NativeEditorSnapshot next;
        Check(history.BaselineChangedSamples == 0 && ReferenceEquals(history.Baseline, baseline),
            "editor baseline starts with zero changed committed samples");
        bool ok = baseline.TryPaintSegment(30, -.8, 60, .8, out next);
        history = history.Commit(next);
        int expected = 0;
        for (int i = 0; i < baseline.Trace.Count; i++)
            if (NativeTrace.IsFinite(baseline.Trace.YAt(i)) &&
                BitConverter.DoubleToInt64Bits(baseline.Trace.YAt(i)) != BitConverter.DoubleToInt64Bits(next.Trace.YAt(i))) expected++;
        Check(ok && expected == 31 && history.BaselineChangedSamples == expected
            && ReferenceEquals(history.Baseline, baseline) && double.IsNaN(next.Trace.YAt(118)) && next.Trace.BreakBefore(188),
            "baseline changed count includes edited finite samples but never counts unchanged gaps or seams");
        var after = history; history = history.Undo();
        Check(history.BaselineChangedSamples == 0 && ReferenceEquals(history.Baseline, baseline),
            "undo updates changed count against the original baseline");
        history = history.Redo();
        Check(history.BaselineChangedSamples == expected && ReferenceEquals(history.Baseline, baseline),
            "redo restores changed count against the same baseline");
        for (int i = 0; i < 25; i++)
        {
            history.Current.TryPaintSegment(5, (i + 1) / 100.0, 5, (i + 1) / 100.0, out next);
            history = history.Commit(next);
        }
        Check(history.UndoDepth == 16 && ReferenceEquals(history.Baseline, baseline)
            && history.BaselineChangedSamples == expected + 1,
            "history eviction does not replace baseline or change its comparison");
        history.Current.TryPaintSegment(5, baseline.Trace.YAt(5), 5, baseline.Trace.YAt(5), out next);
        history = history.Commit(next);
        Check(history.BaselineChangedSamples == expected && history.Undo().BaselineChangedSamples == expected + 1,
            "restoring the original value reduces count and remains undoable");
        double negativeZero = BitConverter.Int64BitsToDouble(unchecked((long)0x8000000000000000UL));
        var zero = new NativeEditorSnapshot(new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, double.NaN }, null, NativeTraceMode.Analog));
        var zeros = new NativeEditorHistory(zero);
        zero.TryPaintSegment(0, negativeZero, 0, negativeZero, out next); zeros = zeros.Commit(next);
        Check(zeros.BaselineChangedSamples == 1 && zeros.Undo().BaselineChangedSamples == 0
            && zeros.RedoDepth == 0, "exact raw-bit comparison distinguishes signed zero but excludes a NaN gap");
        var rng = new Random(35111); int mismatches = 0;
        history = new NativeEditorHistory(baseline);
        for (int i = 0; i < 3500; i++)
        {
            int action = rng.Next(4);
            if (action == 0) history = history.Undo();
            else if (action == 1) history = history.Redo();
            else
            {
                int index = rng.Next(baseline.Trace.Count);
                double value = rng.NextDouble() * 2 - 1;
                if (history.Current.TryPaintSegment(index, value, index, value, out next)) history = history.Commit(next);
            }
            int oracle = 0;
            for (int j = 0; j < baseline.Trace.Count; j++)
                if (NativeTrace.IsFinite(baseline.Trace.YAt(j)) &&
                    BitConverter.DoubleToInt64Bits(baseline.Trace.YAt(j)) != BitConverter.DoubleToInt64Bits(history.Current.Trace.YAt(j))) oracle++;
            if (history.BaselineChangedSamples != oracle || !ReferenceEquals(history.Baseline, baseline)) mismatches++;
        }
        Check(mismatches == 0, "independent baseline-bit oracle checks 3500 edit/undo/redo states");
        Console.WriteLine("Editor baseline oracle: 3500 states, " + mismatches + " mismatches.");
    }
}
