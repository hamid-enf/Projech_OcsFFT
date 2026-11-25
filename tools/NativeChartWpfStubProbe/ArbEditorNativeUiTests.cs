// Product Arb native-preview handler + fake editor/WPF. This is not a real
// XAML, SciChart, Windows rendering, DAC, or hardware test.
using System;
using System.Collections.Generic;
using System.Windows;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void ArbEditorNativeUiTests()
    {
        var editor = new ArbWaveEditorWindow();
        double payloadNaN = BitConverter.Int64BitsToDouble(unchecked((long)0x7ff8000000001234UL));
        double[] a = { -0.0, 2.0, payloadNaN, -1.0 };
        editor.FakeSet(false, a, 4);
        editor.FakeNativeRaw();
        var preview = Window.LastShown as NativeTimePreviewWindow;
        List<UIElement> elements;
        var doc = SignalTimeDocument(preview, out elements);
        Check(preview != null && preview.IsShown && ReferenceEquals(preview.Owner, editor)
            && doc != null && doc.Count == 1 && doc.SeriesAt(0).Name == "RAW A"
            && AnyText(elements, "SOURCE: ARB EDITOR RAW TABLE")
            && AnyText(elements, "before scale, offset, invert and range fit")
            && AnyText(elements, "not DAC output; no auto-refresh")
            && AnyText(elements, "4 samples/s"),
            "Arb raw preview is owned, opt-in, rate/source-labelled, and not called DAC output");
        bool exact = doc != null && doc.SeriesAt(0).Trace.Count == a.Length;
        if (doc != null)
            for (int i = 0; i < a.Length; i++)
                exact &= SameBits(doc.SeriesAt(0).Trace.YAt(i), a[i])
                    && SameBits(doc.SeriesAt(0).Trace.XAt(i), i / 4.0);
        Check(exact, "Arb preview copies every raw sample and time, including signed zero and NaN payload");
        a[1] = 99;
        Check(doc != null && doc.SeriesAt(0).Trace.YAt(1) == 2,
            "an editor mutation cannot rewrite an open native snapshot");
        editor.FakeSet(true, new[] { 10.0, 11.0, 12.0 }, 200);
        editor.FakeNativeRaw();
        var bPreview = Window.LastShown as NativeTimePreviewWindow;
        List<UIElement> bElements; var bDoc = SignalTimeDocument(bPreview, out bElements);
        Check(bDoc != null && bDoc.SeriesAt(0).Name == "RAW B" && bDoc.SeriesAt(0).Trace.YAt(2) == 12
            && AnyText(bElements, "stored channel B") && AnyText(bElements, "200 samples/s")
            && doc.SeriesAt(0).Trace.YAt(1) == 2,
            "active B has an independent stored rate and leaves an earlier A snapshot intact");
        editor.FakeSet(false, new double[8192], 1000); editor.FakeNativeRaw();
        Check(Window.LastShown is NativeTimePreviewWindow && !ReferenceEquals(Window.LastShown, bPreview),
            "maximum supported 8192-sample table opens without truncation");
        Window prior = Window.LastShown;
        editor.FakeSet(false, new double[8193], 1000); editor.FakeNativeRaw();
        bool refused = ReferenceEquals(prior, Window.LastShown) && MessageBox.LastMessage.Contains("no samples are truncated");
        editor.FakeSet(false, new double[1], 1000); editor.FakeNativeRaw();
        refused &= ReferenceEquals(prior, Window.LastShown);
        editor.FakeSet(false, null, 1000); editor.FakeNativeRaw();
        refused &= ReferenceEquals(prior, Window.LastShown);
        editor.FakeSet(false, new double[2], double.NaN); editor.FakeNativeRaw();
        refused &= ReferenceEquals(prior, Window.LastShown) && MessageBox.LastMessage.Contains("existing charts are unchanged");
        Check(refused, "unsupported lengths or invalid stored rates are refused without truncation or a new window");
        var snap = new NativeTimeSnapshot(4, new[] { "A" }, new[] { new[] { 0.0, 1.0 } }, null);
        bool invalidKind = false;
        try { new NativeTimePreviewWindow(snap, "ARB\nEDITOR", "source"); }
        catch (ArgumentException) { invalidKind = true; }
        Check(invalidKind, "native preview rejects multiline source-kind labels");
    }
}
