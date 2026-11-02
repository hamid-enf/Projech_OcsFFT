// Product event handler with fake WPF; no real window rendering or hardware.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

internal static partial class Program
{
    private static void LogicNativeUiTests()
    {
        var la = new LogicAnalyzerWindow(); var words = new uint[12000];
        for (int i = 0; i < words.Length; i++) words[i] = (uint)(i ^ (i << 6));
        var capture = new LogicCapture(words, 1000, 16) { SegmentLength = 3, SegmentOffset = 0, SegmentStarts = new[] { 2004, 2007 } };
        bool[] visible = new bool[16]; visible[0] = visible[2] = visible[6] = true;
        la.FakeSetLogic(capture, false, visible, 2.0002, 2.0098); la.FakeNativeLogic();
        var window = Window.LastShown as NativeDigitalPreviewWindow;
        var all = new List<UIElement>(); if (window != null) Collect((UIElement)window.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var field = typeof(NativeChartSurface).GetField("_document", BindingFlags.NonPublic | BindingFlags.Instance);
        var doc = chart == null ? null : field.GetValue(chart) as NativeChartDocument;
        Check(window != null && window.IsShown && ReferenceEquals(window.Owner, la) && doc != null
            && doc.Count == 3 && doc.SeriesAt(0).Name == "D0" && doc.SeriesAt(1).Name == "D2"
            && doc.SeriesAt(2).Name == "D6" && FindButton(all, "D7: ON") == null
            && AnyText(all, "SOURCE: LOGIC ANALYZER FILTERED CAPTURE")
            && AnyText(all, "filtered record indices 2001–2009 of 12000")
            && AnyText(all, "inter-burst time and continuity unknown")
            && AnyText(all, "2 annotated internal break(s) (gap duration and unmarked gaps unknown)"),
            "native LA preview uses only authorized sparse lanes and labels its filtered record source");
        bool exact = doc != null && doc.SeriesAt(0).Trace.Count == 9;
        if (doc != null) for (int i = 0; i < 9; i++)
            exact &= doc.SeriesAt(0).Trace.XAt(i) == (2001 + i) / 1000.0
                && doc.SeriesAt(0).Trace.YAt(i) == (words[2001 + i] & 1u)
                && doc.SeriesAt(0).Trace.BreakBefore(i) == (i == 3 || i == 6);
        Check(exact, "LA product handler preserves every filtered visible word and explicit seams");
        Window previous = Window.LastShown;
        la.FakeSetLogic(capture, true, visible, 2.0002, 2.0098); la.FakeNativeLogic();
        Check(ReferenceEquals(previous, Window.LastShown) && MessageBox.LastMessage.Contains("Stop Live"),
            "LA native snapshot refuses a stale frozen capture while Live is active");
        la.FakeSetLogic(capture, false, new bool[16], 2.0002, 2.0098); la.FakeNativeLogic();
        Check(ReferenceEquals(previous, Window.LastShown) && MessageBox.LastMessage.Contains("authorized")
            && MessageBox.LastMessage.Contains("unchanged"), "LA preview refuses hidden or disconnected lanes without changing capture");
        la.FakeSetLogic(capture, false, visible, 0, 11); la.FakeNativeLogic();
        Check(ReferenceEquals(previous, Window.LastShown) && MessageBox.LastMessage.Contains("8192")
            && MessageBox.LastMessage.Contains("unchanged"), "LA preview refuses oversize rather than silently cropping");
        la.FakeSetLogic(null, false, visible, 0, 1); la.FakeNativeLogic();
        Check(ReferenceEquals(previous, Window.LastShown) && MessageBox.LastMessage.Contains("finite logic record"),
            "LA preview needs an existing finite capture");
    }
}
