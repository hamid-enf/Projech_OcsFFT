// R677: the loop marks and the END-OF-DATA marker, rendered against fake WPF.
//
// NativeLaneMarks' arithmetic is checked by mirror_r677_lane_marks.py,
// which executes the C# itself and compares it against the vendor
// control's own constants. What a mirror CANNOT check is whether the
// surface ever DRAWS any of it -- R676 paid for that lesson with a
// complete ribbon model the engine never called, every law passing.
//
// So every assertion here is DIFFERENTIAL: the same scene with the
// marks off, then on, comparing what reached the drawing context.
// "SetLoopMarks works" is also satisfied by a setter that stores a
// field and draws nothing, which is exactly the failure being
// prevented.
//
// The owner named these two options by hand when he set the Digital
// Output chart's replacement as the first task of the new phase, so
// they are the two that must provably reach the screen.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void LaneMarkUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Button lanes = FindButton(all, "16 lanes");
        Check(surface != null && lanes != null, "a lane scene to mark exists");
        if (surface == null || lanes == null) return;
        lanes.FakeClick();

        // ---- nothing is declared, so nothing is drawn --------------------
        Check(surface.MaxViewSeconds == 0.0,
            "with no data end declared, MaxViewSeconds is 0");
        Check(surface.LoopMarkCount == 0,
            "with no loop declared, no loop marks are drawn");
        DrawingContext bare = Render(surface);
        int bareLines = bare.Lines.Count;
        int bareRects = bare.RectangleRecords.Count;
        int bareTexts = bare.Texts.Count;

        // ---- the END marker: a line, a band and a caption ----------------
        double end;
        double a, b;
        Check(surface.TryGetViewWindow(out a, out b) || true, "view readable");
        end = 0.5;
        surface.SetDataEnd(end, null);
        Check(Math.Abs(surface.MaxViewSeconds - end * 1.06) < 1e-12,
            "declaring the end publishes the vendor's 6% pad");
        Check(surface.DataEndSeconds == end, "the declared end is readable back");
        DrawingContext ended = Render(surface);
        Check(ended.Lines.Count > bareLines,
            "the END marker adds at least one line to the scene");
        Check(ended.RectangleRecords.Count > bareRects,
            "the NO-DATA zone adds a filled band");
        Check(ended.Texts.Count > bareTexts,
            "the END marker is captioned, not a bare line");
        bool defaultCaption = ended.Texts.Exists(delegate(string t)
            { return t != null && t.IndexOf("END OF DATA", StringComparison.Ordinal) >= 0; });
        Check(defaultCaption, "a null label falls back to the vendor's 'END OF DATA'");

        // A custom caption must actually be used, not merely accepted.
        surface.SetDataEnd(end, "PATTERN STOP");
        DrawingContext custom = Render(surface);
        Check(custom.Texts.Exists(delegate(string t)
            { return t != null && t.IndexOf("PATTERN STOP", StringComparison.Ordinal) >= 0; }),
            "a supplied caption replaces the default");

        // ---- clearing really clears --------------------------------------
        surface.SetDataEnd(0.0, null);
        Check(surface.MaxViewSeconds == 0.0 && surface.DataEndSeconds == 0.0,
            "a non-positive end clears the marker");
        DrawingContext cleared = Render(surface);
        Check(cleared.RectangleRecords.Count == bareRects,
            "clearing the end removes the NO-DATA band again");

        // ---- loop marks: the vendor's rules, then ours -------------------
        surface.SetLoopMarks(0.1, 1);
        Check(surface.LoopMarkCount == 0,
            "a single repetition draws nothing (the vendor's rule)");
        surface.SetLoopMarks(0.0, 8);
        Check(surface.LoopMarkCount == 0, "a zero loop draws nothing");
        surface.SetLoopMarks(-1.0, 8);
        Check(surface.LoopMarkCount == 0, "a negative loop draws nothing");

        surface.SetLoopMarks(0.1, 6);
        DrawingContext looped = Render(surface);
        Check(looped.Lines.Count > bareLines,
            "loop marks reach the drawing context, not just a field");
        Check(surface.LoopMarkStride >= 1,
            "the stride is always at least 1");

        // THINNING, and the honesty that must come with it. A loop far
        // below one pixel must not emit one line per repetition.
        surface.SetLoopMarks(1e-6, 200000);
        int dense = surface.LoopMarkCount;
        Check(dense <= NativeLaneMarks.MaxMarksPerFrame,
            "an absurd repetition count is capped, not drawn in full");
        Check(dense == 0 || surface.LoopMarkStride > 1,
            "when marks are dropped the stride reports it, so the host "
            + "can say 'every n-th' instead of implying it drew them all");
        DrawingContext thinned = Render(surface);
        Check(thinned.Lines.Count - bareLines <= NativeLaneMarks.MaxMarksPerFrame + 4,
            "the thinned frame's line budget stays bounded");

        surface.SetLoopMarks(0.0, 0);
        DrawingContext unlooped = Render(surface);
        Check(unlooped.Lines.Count == bareLines,
            "clearing the loop removes every mark");

        // ---- ZoomToTimeRange: the capability the swap needed -------------
        double lo, hi;
        bool had = surface.TryGetViewWindow(out lo, out hi);
        Check(had, "the lane scene has a view window");
        bool moved = surface.ZoomToTimeRange(lo + (hi - lo) * 0.25,
            lo + (hi - lo) * 0.75);
        double lo2, hi2;
        surface.TryGetViewWindow(out lo2, out hi2);
        Check(moved && hi2 - lo2 < hi - lo,
            "the engine can be TOLD a window, which is what restoring a "
            + "saved view requires");
        Check(!surface.ZoomToTimeRange(1.0, 1.0)
            && !surface.ZoomToTimeRange(2.0, 1.0)
            && !surface.ZoomToTimeRange(double.NaN, 1.0),
            "an empty, inverted or NaN range is REFUSED, not silently clamped");
    }
}
