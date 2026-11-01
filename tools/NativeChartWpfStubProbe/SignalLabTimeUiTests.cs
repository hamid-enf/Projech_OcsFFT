// Actual OnPreview extracted from the product file, actual native seam/window,
// and fake XAML fields, WPF, Core generators/planner and product chart.
// This is not a Windows build, real generation, SciChart, acquisition or DPI test.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

internal static partial class Program
{
    private static SignalRecipe FakeTimeRecipe(bool dual, bool sum)
    {
        double payloadNaN = BitConverter.Int64BitsToDouble(unchecked((long)0x7ff8000000001234UL));
        return new SignalRecipe
        {
            SampleRateHz = 4, Data = new[] { -0.0, 1.0, payloadNaN, 2.0, -1.0 },
            ChannelB = dual ? new SignalRecipe { SampleRateHz = 4, Data = new[] { 2.0, -3.0, 4.0, 5.0, double.PositiveInfinity } } : null,
            ChannelBSumEnabled = sum
        };
    }

    private static NativeChartDocument SignalTimeDocument(NativeTimePreviewWindow preview, out List<UIElement> items)
    {
        items = new List<UIElement>();
        if (preview == null) return null;
        Collect((UIElement)preview.Content, items);
        var chart = items.Find(x => x is NativeChartSurface) as NativeChartSurface;
        if (chart == null) return null;
        return typeof(NativeChartSurface).GetField("_document", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(chart) as NativeChartDocument;
    }

    private static bool SignalTimeMatches(NativeChartDocument document, SignalLabWindow lab, int[] indices, string[] names)
    {
        if (document == null || document.Count != indices.Length || indices.Length != names.Length) return false;
        for (int row = 0; row < indices.Length; row++)
        {
            var trace = document.SeriesAt(row).Trace;
            var expected = lab.PreviewChart.Lines[indices[row]];
            if (expected == null || trace.Count != expected.Length || document.SeriesAt(row).Name != names[row]) return false;
            for (int i = 0; i < expected.Length; i++)
                if (!SameBits(trace.YAt(i), expected[i]) || !SameBits(trace.XAt(i), i / lab.PreviewChart.LineRate)) return false;
        }
        return true;
    }

    private static void SignalLabTimeUiTests()
    {
        bool everyMode = true, everySource = true;
        for (int fixture = 0; fixture < 6; fixture++)
        {
            int mode = fixture == 5 ? 3 : fixture;
            bool sum = fixture == 5;
            var lab = new SignalLabWindow { FakeRecipe = FakeTimeRecipe(true, sum), FakeView = mode, FakeMath = SignalLabMathOp.Multiply };
            lab.FakeSeamless = false; lab.FakePreview();
            int productSets = lab.PreviewChart.SetCount;
            lab.FakeNative(); var preview = Window.LastShown as NativeTimePreviewWindow;
            List<UIElement> items; var doc = SignalTimeDocument(preview, out items);
            int[] indices = mode == 0 ? new[] { 0 } : mode == 1 ? new[] { 1 } : mode == 2 ? new[] { 2 }
                : mode == 4 || sum ? new[] { 0, 1, 2 } : new[] { 0, 1 };
            string[] names = mode == 0 ? new[] { "CH A" } : mode == 1 ? new[] { "CH B" } : mode == 2 ? new[] { "MATH" }
                : mode == 4 || sum ? new[] { "CH A", "CH B", "MATH" } : new[] { "CH A", "CH B" };
            everyMode &= SignalTimeMatches(doc, lab, indices, names);
            everySource &= preview != null && ReferenceEquals(preview.Owner, lab) && preview.IsShown
                && AnyText(items, "last successful YT preview") && AnyText(items, "not current edits; no auto-refresh")
                && AnyText(items, "shared Y; Math units may differ") && AnyText(items, "Math A×B")
                && AnyText(items, "no acquisition or measurement") && lab.PreviewChart.SetCount == productSets;
        }
        Check(everyMode, "each Signal Lab YT mode copies precisely its selected post-processing product arrays bit for bit");
        Check(everySource, "owned native YT windows disclose snapshot age, synthetic origin and mixed Math units without touching the product chart");

        var auto = new SignalLabWindow { FakeRecipe = FakeTimeRecipe(false, false),
            FakeRebuiltRecipe = FakeTimeRecipe(true, false), FakeView = 4 };
        auto.FakePreview(); auto.FakeNative();
        List<UIElement> autoItems; var autoDoc = SignalTimeDocument(Window.LastShown as NativeTimePreviewWindow, out autoItems);
        Check(SignalTimeMatches(autoDoc, auto, new[] { 0, 1, 2 }, new[] { "CH A", "CH B", "MATH" })
            && auto.FakeRetainedA == 5 && auto.FakeRetainedRate == 4,
            "auto-enabled channel B uses rebuilt product arrays, not the initial single-channel recipe");

        var single = new SignalLabWindow { FakeRecipe = FakeTimeRecipe(false, false), FakeView = 0 };
        single.FakeSeamless = false; single.FakePreview(); single.FakeNative();
        var first = Window.LastShown as NativeTimePreviewWindow;
        List<UIElement> firstItems; var firstDoc = SignalTimeDocument(first, out firstItems);
        Check(SignalTimeMatches(firstDoc, single, new[] { 0 }, new[] { "CH A" }) && single.FakeRetainedA == 0
            && AnyText(firstItems, "Math n/a"), "single-channel snapshot uses the actual product array, not the empty retained-play list");
        if (firstDoc == null) return;
        long original = BitConverter.DoubleToInt64Bits(firstDoc.SeriesAt(0).Trace.YAt(1));
        single.FakeRecipe.Data[1] = 99; // editing the recipe does not compute a new preview
        int oldSets = single.PreviewChart.SetCount;
        single.FakeNative(); var second = Window.LastShown as NativeTimePreviewWindow;
        List<UIElement> secondItems; var secondDoc = SignalTimeDocument(second, out secondItems);
        Check(secondDoc != null && !ReferenceEquals(first, second)
            && BitConverter.DoubleToInt64Bits(secondDoc.SeriesAt(0).Trace.YAt(1)) == original
            && BitConverter.DoubleToInt64Bits(firstDoc.SeriesAt(0).Trace.YAt(1)) == original
            && single.PreviewChart.SetCount == oldSets && AnyText(secondItems, "not current edits"),
            "editing a recipe cannot mutate or silently refresh either the open or next copied snapshot");
        single.FakeBuildError = "invalid edit"; single.FakePreview(); single.FakeNative();
        List<UIElement> invalidItems; var invalidDoc = SignalTimeDocument(Window.LastShown as NativeTimePreviewWindow, out invalidItems);
        Check(invalidDoc != null && BitConverter.DoubleToInt64Bits(invalidDoc.SeriesAt(0).Trace.YAt(1)) == original,
            "an invalid edit keeps the explicitly labelled last successful snapshot");
        single.FakeBuildError = null; single.FakePreview(); single.FakeNative();
        List<UIElement> newerItems; var newerDoc = SignalTimeDocument(Window.LastShown as NativeTimePreviewWindow, out newerItems);
        Check(newerDoc != null && newerDoc.SeriesAt(0).Trace.YAt(1) == 99
            && BitConverter.DoubleToInt64Bits(firstDoc.SeriesAt(0).Trace.YAt(1)) == original,
            "a later successful preview creates new data while older windows stay immutable");

        bool refusesOtherSources = true;
        foreach (string source in new[] { "played", "recorded", "loaded", null })
        {
            single.FakeSource = source; var shown = Window.LastShown; single.FakeNative();
            refusesOtherSources &= ReferenceEquals(shown, Window.LastShown) && MessageBox.LastMessage.Contains("successful YT recipe Preview");
        }
        single.FakeSource = "recipe"; single.FakePlaying = true;
        var previous = Window.LastShown; single.FakeNative(); refusesOtherSources &= ReferenceEquals(previous, Window.LastShown);
        single.FakePlaying = false; single.FakeXy = true; single.FakeNative(); refusesOtherSources &= ReferenceEquals(previous, Window.LastShown);
        Check(refusesOtherSources, "native YT refuses playing, XY, played, recorded, loaded and absent product sources");

        var xy = new SignalLabWindow { FakeRecipe = FakeTimeRecipe(true, false), FakeXy = true };
        xy.FakePreview(); previous = Window.LastShown; xy.FakeXy = false; xy.FakeNative();
        Check(xy.FakeXyCalls == 1 && ReferenceEquals(previous, Window.LastShown),
            "a successful XY product preview cannot publish an old or new native YT snapshot");

        single.FakeXy = false; single.FakeRecipe.ThrowGenerate = true; single.FakePreview();
        previous = Window.LastShown; single.FakeNative();
        Check(ReferenceEquals(previous, Window.LastShown) && MessageBox.LastMessage.Contains("successful YT recipe Preview")
            && BitConverter.DoubleToInt64Bits(firstDoc.SeriesAt(0).Trace.YAt(1)) == original,
            "a valid attempt that fails generation invalidates publication without mutating old windows");
        single.FakeRecipe.ThrowGenerate = false; single.FakePreview();
        single.PreviewChart.ThrowOnLine = 0; single.FakePreview(); single.PreviewChart.ThrowOnLine = -1;
        previous = Window.LastShown; single.FakeNative();
        Check(ReferenceEquals(previous, Window.LastShown), "a product chart failure cannot publish a partial snapshot");

        var limited = new SignalLabWindow { FakeRecipe = FakeTimeRecipe(false, false) };
        limited.FakeRecipe.Data[0] = 1000000001.0; string priorMessage = MessageBox.LastMessage;
        limited.FakePreview(); bool noProductFailure = MessageBox.LastMessage == priorMessage;
        previous = Window.LastShown; int sets = limited.PreviewChart.SetCount; limited.FakeNative();
        Check(noProductFailure && sets == 1 && ReferenceEquals(previous, Window.LastShown)
            && limited.PreviewChart.Lines[0][0] == 1000000001.0 && limited.FakeStatus.StartsWith("preview"),
            "unsupported native coordinates refuse only the copy after the product chart succeeds");

        var corrected = new SignalLabWindow { FakeRecipe = FakeTimeRecipe(true, false), FakeView = 4 };
        corrected.FakeSeamless = true; corrected.FakePreview(); corrected.FakeNative();
        List<UIElement> correctedItems; var correctedDoc = SignalTimeDocument(Window.LastShown as NativeTimePreviewWindow, out correctedItems);
        Check(SignalTimeMatches(correctedDoc, corrected, new[] { 0, 1, 2 }, new[] { "CH A", "CH B", "MATH" })
            && correctedDoc.SeriesAt(0).Trace.YAt(1) == 1.125 && AnyText(correctedItems, "seamless option ON"),
            "snapshot follows the product post-continuity arrays and labels the option without claiming it applied universally");
        int chartSets = corrected.PreviewChart.SetCount; previous = Window.LastShown; Window.RejectNextShow = true; corrected.FakeNative();
        Check(ReferenceEquals(previous, Window.LastShown) && MessageBox.LastMessage.Contains("existing chart is unchanged")
            && corrected.PreviewChart.SetCount == chartSets, "native window-show failure is contained without changing the product chart");
    }
}
