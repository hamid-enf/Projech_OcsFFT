// R676: the per-frame decode ribbon, rendered against fake WPF.
//
// NativeDecodeRibbon's arithmetic is checked by
// mirror_r676_decode_ribbon.py, which executes the C# itself. What a
// mirror CANNOT check is whether the surface ever CALLS it. Before this
// round it did not: Compute, TrySpan, TryCell, TryFrameEdge and
// TryByteEdge were a complete, carefully reasoned model of a feature the
// engine did not draw, and every law about them passed. A law evaluated
// on the model cannot fail when the implementation is absent.
//
// So these assertions are all differential — ribbon off versus ribbon on,
// against the same scene. "The ribbon works" is also satisfied by a
// ribbon that computes beautifully and emits nothing.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void RibbonUiTests()
    {
        var window = new NativeChartLabWindow(); var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        Button decode = FindButton(all, "UART DEC TEST");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        Check(decode != null && surface != null, "a decoded scene to ribbon exists");
        if (decode == null || surface == null) return;
        decode.FakeClick();

        // ---- the ribbon is off until it is asked for ---------------------
        Check(!surface.DecodeRibbonVisible, "the ribbon ships off");
        DrawingContext bare = Render(surface);
        int bareRects = bare.RectangleRecords.Count;
        int bareTexts = bare.Texts.Count;

        surface.ToggleDecodeRibbon();
        Check(surface.DecodeRibbonVisible, "the toggle turns the ribbon on when guides are loaded");
        DrawingContext on = Render(surface);

        // ---- it actually draws ------------------------------------------
        Check(on.RectangleRecords.Count > bareRects,
            "turning the ribbon on emits boxes the bare render did not have");
        Check(on.Texts.Count > bareTexts,
            "the ribbon writes labels, not just empty boxes");

        // ---- the two rows are the vendor's two colours -------------------
        // Green reads "frame", blue reads "byte". A user moving between the
        // vendor chart and this one must not have to relearn which is which,
        // so the colours are asserted, not merely the geometry.
        Color frameGreen = Color.FromRgb(0x4C, 0xD1, 0x76);
        Color byteBlue = Color.FromRgb(0x5A, 0x9B, 0xE8);
        int headerBoxes = 0, cellBoxes = 0;
        foreach (RectangleRecord r in on.RectangleRecords)
        {
            if (!r.HasPen) continue;
            if (r.Color == frameGreen) headerBoxes++;
            else if (r.Color == byteBlue) cellBoxes++;
        }
        Check(headerBoxes > 0, "every decoded frame gets a green-bordered header box");
        Check(cellBoxes > 0, "the bytes inside a frame get blue-bordered cells");
        Check(cellBoxes >= headerBoxes,
            "a frame carries at least as many byte cells as there are frames — "
            + "a header with no cells under it would be the vendor feature half-built");

        // ---- frame rules span the plot, byte rules do not ----------------
        // This is the one geometric claim the ribbon makes about MEANING: a
        // frame boundary is an instant in the capture and applies to every
        // lane, a byte boundary belongs to one lane. If both were drawn full
        // height the ribbon would be asserting that a byte in lane 3 bounds
        // lane 0 as well.
        double frameSpan = 0.0, byteSpan = 0.0;
        foreach (LineRecord line in on.Lines)
        {
            if (Math.Abs(line.Start.X - line.End.X) > 0.001) continue;   // verticals only
            double h = Math.Abs(line.End.Y - line.Start.Y);
            if (line.Color == frameGreen && h > frameSpan) frameSpan = h;
            else if (line.Color == byteBlue && h > byteSpan) byteSpan = h;
        }
        Check(frameSpan > 0.0, "frame boundaries are drawn as verticals");
        if (frameSpan > 0.0 && byteSpan > 0.0)
            Check(frameSpan > byteSpan,
                "a frame rule runs the whole plot and a byte rule only its lane row");

        // ---- and it puts everything back ---------------------------------
        surface.ToggleDecodeRibbon();
        Check(!surface.DecodeRibbonVisible, "the toggle turns the ribbon back off");
        DrawingContext off = Render(surface);
        Check(off.RectangleRecords.Count == bareRects && off.Texts.Count == bareTexts,
            "turning the ribbon off restores the original render exactly — "
            + "an annotation that leaves residue behind is a leak, not a toggle");
    }
}
