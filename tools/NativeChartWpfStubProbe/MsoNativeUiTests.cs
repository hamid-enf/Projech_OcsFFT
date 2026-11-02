// Actual product partial with fake WPF/MSO shell; not WPF drawing or hardware.
using System;
using System.Collections.Generic;
using System.Windows;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void MsoNativeUiTests()
    {
        var mso = new MixedSignalWindow();
        double[] a = new double[12000], b = new double[12000];
        for (int i = 0; i < a.Length; i++) { a[i] = i * .25; b[i] = -i; }
        mso.FakeSetMso(new[] { a, b }, 1000, 0, 2.0002, 2.0098, "synthetic demo (777 Hz)");
        mso.FakeNativeMso();
        var window = Window.LastShown as NativeTimePreviewWindow;
        List<UIElement> all; var doc = SignalTimeDocument(window, out all);
        Check(window != null && window.IsShown && ReferenceEquals(window.Owner, mso)
            && doc != null && doc.Count == 2 && doc.SeriesAt(0).Name == "CH1"
            && AnyText(all, "SOURCE: MSO ALIGNED ANALOG VIEW") && AnyText(all, "synthetic demo")
            && AnyText(all, "aligned analog view indices 2001–2009 of 12000")
            && AnyText(all, "may be interpolated; timing/continuity unverified; no digital/math; no auto-refresh")
            && AnyText(all, "source time (2001+i)/fs"),
            "native MSO preview is source-labelled, owned, explicitly aligned and non-live");
        bool exact = doc != null && doc.SeriesAt(0).Trace.Count == 9;
        if (doc != null)
            for (int i = 0; i < 9; i++)
                exact &= doc.SeriesAt(0).Trace.XAt(i) == (2001 + i) / 1000.0
                    && doc.SeriesAt(0).Trace.YAt(i) == a[2001 + i]
                    && doc.SeriesAt(1).Trace.YAt(i) == b[2001 + i];
        Check(exact, "native MSO UI forwards exact viewport slice and original source index times");
        a[2001] = 99999;
        Check(doc != null && doc.SeriesAt(0).Trace.YAt(0) == 2001 * .25,
            "MSO snapshot does not alias later view edits");
        Window before = Window.LastShown;
        mso.FakeSetMso(new[] { a }, 1, 0, 0, 8192, "board view"); mso.FakeNativeMso();
        Check(ReferenceEquals(before, Window.LastShown) && MessageBox.LastMessage.Contains("at most 8192")
            && MessageBox.LastMessage.Contains("unchanged"), "oversized MSO visible interval gives a zoom instruction without opening a cropped view");
        mso.FakeSetMso(new[] { a }, 1, 1000, 0, 8, "deep multi-burst"); mso.FakeNativeMso();
        Check(ReferenceEquals(before, Window.LastShown) && MessageBox.LastMessage.Contains("Multi-burst"),
            "unknown multi-burst timing is refused without joining boundaries");
        mso.FakeSetMso(null, 1, 0, 0, 10, ""); mso.FakeNativeMso();
        Check(ReferenceEquals(before, Window.LastShown) && MessageBox.LastMessage.Contains("first"),
            "missing capture is not replaced by a synthetic board view");
        mso.FakeSetMso(new[] { a }, 1000, 0, 0, .004, "file.enfcap\nsource"); mso.FakeNativeMso();
        var fileWindow = Window.LastShown as NativeTimePreviewWindow;
        List<UIElement> fileElements; var fileDoc = SignalTimeDocument(fileWindow, out fileElements);
        Check(fileDoc != null && AnyText(fileElements, "file.enfcap source") && !ReferenceEquals(before, fileWindow),
            "file-source note remains distinguishable and control characters are sanitized");

        var words = new uint[a.Length]; for (int i = 0; i < words.Length; i++) words[i] = (uint)(i ^ (i << 6));
        mso.FakeSetMso(new[] { a }, 1000, 0, 2.0002, 2.0098, "synthetic digital demo");
        mso.FakeSetDigital(words, 16, 7); mso.FakeNativeDigital();
        var digitalWindow = Window.LastShown as NativeDigitalPreviewWindow;
        var digitalElements = new List<UIElement>();
        if (digitalWindow != null) Collect((UIElement)digitalWindow.Content, digitalElements);
        var digitalChart = digitalElements.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var digitalDocField = typeof(NativeChartSurface).GetField("_document", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var digitalDoc = digitalChart == null ? null : digitalDocField.GetValue(digitalChart) as NativeChartDocument;
        Check(digitalWindow != null && digitalWindow.IsShown && ReferenceEquals(digitalWindow.Owner, mso)
            && digitalDoc != null && digitalDoc.Count == 7 && digitalDoc.SeriesAt(6).Name == "D6"
            && FindButton(digitalElements, "D7: ON") == null
            && AnyText(digitalElements, "SOURCE: MSO ALIGNED DIGITAL VIEW")
            && AnyText(digitalElements, "synthetic digital demo") && AnyText(digitalElements, "may be ZOH-aligned; timing/continuity unverified")
            && AnyText(digitalElements, "aligned digital view indices 2001–2009 of 12000"),
            "native digital preview is source-labelled, optional, and capped to seven authorized lanes");
        bool digitalExact = digitalDoc != null && digitalDoc.SeriesAt(0).Trace.Count == 9;
        if (digitalDoc != null) for (int lane = 0; lane < 7; lane++) for (int i = 0; i < 9; i++)
            digitalExact &= digitalDoc.SeriesAt(lane).Trace.XAt(i) == (2001 + i) / 1000.0
                && digitalDoc.SeriesAt(lane).Trace.YAt(i) == ((words[2001 + i] >> lane) & 1u);
        Check(digitalExact, "digital UI forwards every aligned visible word bit at its original source time");
        var d1 = FindButton(digitalElements, "D1: ON");
        var digitalView = digitalChart == null ? default(NativeViewport) : digitalChart.Viewport;
        if (d1 != null) d1.FakeClick();
        Check(d1 != null && digitalChart.VisibleMask == 125 && d1.Content.ToString() == "D1: OFF"
            && SameView(digitalView, digitalChart.Viewport), "digital visibility changes only the isolated preview mask");
        double bit = digitalDoc == null ? -1 : digitalDoc.SeriesAt(0).Trace.YAt(0); words[2001] ^= 1;
        Check(digitalDoc != null && digitalDoc.SeriesAt(0).Trace.YAt(0) == bit, "digital source mutation cannot alter the open snapshot");
        Window oldDigital = Window.LastShown;
        mso.FakeSetMso(new[] { a }, 1, 1000, 0, 8, "multi-burst"); mso.FakeSetDigital(words, 16, 7); mso.FakeNativeDigital();
        Check(ReferenceEquals(oldDigital, Window.LastShown) && MessageBox.LastMessage.Contains("Multi-burst"),
            "digital preview refuses unknown burst timing and leaves the existing view intact");

        // The legacy mixed container can hold a generated opposite domain.
        // Exercise the real preview handlers rather than exposing those arrays
        // as measured analog or digital capture data.
        mso.FakeSetMso(new[] { a }, 1000, 0, 0, .004, "single-domain synthetic fixture");
        mso.FakeSetDigital(words, 7, 7);
        Window beforeDerived = Window.LastShown;
        mso.FakeSetDerivedDomains(true, false); mso.FakeNativeMso();
        Check(ReferenceEquals(beforeDerived, Window.LastShown)
            && MessageBox.LastMessage.Contains("monitor is derived") && MessageBox.LastMessage.Contains("unchanged"),
            "native analog preview refuses the generated digital monitor");
        mso.FakeSetDerivedDomains(false, true); mso.FakeNativeDigital();
        Check(ReferenceEquals(beforeDerived, Window.LastShown)
            && MessageBox.LastMessage.Contains("comparator is derived") && MessageBox.LastMessage.Contains("unchanged"),
            "native digital preview refuses the generated analog comparator");
    }
}
