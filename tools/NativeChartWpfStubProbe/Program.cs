// Executes the actual lab window and chart handlers with synthetic WPF types.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

internal static partial class Program
{
    private static int _pass, _fail;
    private static void Check(bool condition, string name)
    { if (condition) _pass++; else { _fail++; Console.WriteLine("FAIL: " + name); } }
    private static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-9; }

    private static void Collect(UIElement node, List<UIElement> found)
    {
        found.Add(node);
        var scroll = node as ScrollViewer;
        if (scroll != null && scroll.Content is UIElement) Collect((UIElement)scroll.Content, found);
        var grid = node as Grid;
        if (grid != null) foreach (UIElement child in grid.Children) Collect(child, found);
        var stack = node as StackPanel;
        if (stack != null) foreach (UIElement child in stack.Children) Collect(child, found);
        var wrap = node as WrapPanel;
        if (wrap != null) foreach (UIElement child in wrap.Children) Collect(child, found);
    }

    private static Button FindButton(List<UIElement> all, string name)
    {
        return all.Find(x => x is Button && ((Button)x).Content != null
            && ((Button)x).Content.ToString() == name) as Button;
    }

    private static MouseButtonEventArgs Down(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), LeftButton = MouseButtonState.Pressed }; }
    private static MouseButtonEventArgs Up(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), LeftButton = MouseButtonState.Released }; }
    private static MouseEventArgs Move(double x, double y, MouseButtonState state)
    { return new MouseEventArgs { Position = new Point(x, y), LeftButton = state }; }

    public static int Main()
    {
        object icon = new object();
        Application.Current = new Application { MainWindow = new Window { Icon = icon } };
        var window = new NativeChartLabWindow();
        var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        var surface = all.Find(x => x is NativeChartSurface) as NativeChartSurface;
        var analog = FindButton(all, "Analog clean");
        var analogGap = FindButton(all, "Analog gap + peak");
        var digital = FindButton(all, "Digital clean");
        var digitalGap = FindButton(all, "Digital + gaps");
        var zoomIn = FindButton(all, "Zoom in +");
        var zoomOut = FindButton(all, "Zoom out -");
        var panLeft = FindButton(all, "Move left");
        var panRight = FindButton(all, "Move right");
        var fit = FindButton(all, "Fit view");
        var header = all.Find(x => x is TextBlock && ((TextBlock)x).Text != null
            && ((TextBlock)x).Text.Contains("SYNTHETIC DATA ONLY")) as TextBlock;
        var state = all.Find(x => x is TextBlock && ((TextBlock)x).Text != null
            && ((TextBlock)x).Text.Contains("Analog CLEAN")) as TextBlock;
        var pointer = all.Find(x => x is TextBlock && ((TextBlock)x).Text != null
            && ((TextBlock)x).Text.Contains("Pointer:")) as TextBlock;
        Check(window.Title.Contains("Experimental") && window.Title.Contains(BuildInfo.Id) && ReferenceEquals(window.Icon, icon), "lab title and inherited icon");
        Check(BuildInfo.Tag.StartsWith(BuildInfo.Id + " ", StringComparison.Ordinal),
            "runtime title ID matches the first token of the build tag");
        Check(surface != null && analog != null && analogGap != null && digital != null && digitalGap != null
            && zoomIn != null && zoomOut != null && panLeft != null && panRight != null && fit != null,
            "surface and all explicit controls exist");
        Check(header != null && state != null && state.Text.Contains("1025 samples") && state.Text.Contains("FULL VIEW"),
            "synthetic label and clean initial status");
        Check(pointer != null && pointer.Text.Contains("not a measurement"), "pointer is explicitly not a measurement");
        if (surface == null || analog == null || analogGap == null || digital == null || digitalGap == null
            || zoomIn == null || zoomOut == null || panLeft == null || panRight == null || fit == null
            || state == null || pointer == null) return 1;
        Check(surface.IsFullView && Near(surface.Viewport.XMin, 0) && Near(surface.Viewport.XMax, 1)
            && Near(surface.Viewport.YMin, -.8) && Near(surface.Viewport.YMax, .8), "initial clean analog full view");
        Check(surface.ValueAxisOnRight, "analog Y axis defaults to the right");
        surface.ToggleValueAxisSide(); // keep legacy gesture tests at their established left-axis coordinates
        var ctx = new DrawingContext();
        surface.FakeRender(ctx);
        Check(ctx.CyanLines == 1024 && ctx.AmberLines == 0 && ctx.Labels == 11 && ctx.ClipDepth == 0 && !ctx.NonFinitePoint,
            "clean analog draws every adjacent segment with balanced clip");
        fit.FakeClick();
        Check(surface.IsFullView && state.Text.Contains("Fit: full range restored"), "fit on full view explains no range change");
        panLeft.FakeClick();
        Check(!surface.IsFullView && Near(surface.Viewport.XMin, -.25) && state.Text.Contains("View moved"),
            "pan from full view can show bounded blank space");
        fit.FakeClick();
        zoomIn.FakeClick();
        Check(Near(surface.Viewport.XMin, .25) && Near(surface.Viewport.XMax, .75)
            && state.Text.Contains("CUSTOM VIEW"), "zoom-in button halves visible range");
        zoomOut.FakeClick();
        Check(surface.IsFullView && Near(surface.Viewport.XMin, 0) && Near(surface.Viewport.XMax, 1),
            "zoom-out button restores full range");
        zoomOut.FakeClick();
        Check(!surface.IsFullView && Near(surface.Viewport.XMin, -.5) && Near(surface.Viewport.XMax, 1.5)
            && state.Text.Contains("Zoomed out"), "zoom-out can show bounded blank space");
        fit.FakeClick();
        zoomIn.FakeClick();
        panRight.FakeClick();
        Check(Near(surface.Viewport.XMin, .375) && Near(surface.Viewport.XMax, .875), "move-right button shifts view later");
        panLeft.FakeClick();
        Check(Near(surface.Viewport.XMin, .25) && Near(surface.Viewport.XMax, .75), "move-left button shifts view earlier");
        fit.FakeClick();
        Check(surface.IsFullView && state.Text.Contains("FULL VIEW") && state.Text.Contains("Fit: full range restored"),
            "Fit restores full view after button navigation");

        // The fake surface is 900x480: plot is (50,10)..(888,448).
        double quarter = 50 + 838 * .25, center = 50 + 838 * .5, middleY = 10 + 438 * .5;
        var down = Down(quarter, middleY); var up = Up(quarter, middleY);
        surface.FakeDown(down); surface.FakeUp(up);
        Check(down.Handled && up.Handled && !surface.IsMouseCaptured && surface.IsFullView,
            "left single click no longer zooms");
        var right = Down(quarter, middleY);
        surface.FakeRightDown(right); surface.FakeRightUp(Up(quarter, middleY));
        Check(right.Handled && surface.IsFullView && !surface.IsMouseCaptured, "right single click no longer zooms");
        var outsideRight = Down(5, 5);
        surface.FakeRightDown(outsideRight);
        Check(!outsideRight.Handled && surface.IsFullView, "right click outside plot is ignored");
        var outsideLeft = Down(5, 5); surface.FakeDown(outsideLeft); surface.FakeUp(Up(5, 5));
        Check(!outsideLeft.Handled && surface.IsFullView && !surface.IsMouseCaptured, "left click outside plot is ignored");
        var wheel = new MouseWheelEventArgs { Delta = 120, Position = new Point(50 + 838 * .75, middleY) };
        surface.FakeWheel(wheel);
        Check(wheel.Handled && Near(surface.Viewport.XMin, .15) && Near(surface.Viewport.XMax, .95),
            "wheel inside plot zooms around pointer");
        var before = surface.Viewport;
        var outside = new MouseWheelEventArgs { Delta = 120, Position = new Point(5, 5) };
        surface.FakeWheel(outside);
        Check(!outside.Handled && Near(before.XMin, surface.Viewport.XMin), "wheel outside plot ignored");
        var zeroWheel = new MouseWheelEventArgs { Delta = 0, Position = new Point(center, middleY) };
        surface.FakeWheel(zeroWheel);
        Check(!zeroWheel.Handled && Near(before.XMin, surface.Viewport.XMin), "zero wheel delta is ignored");
        var wheelOut = new MouseWheelEventArgs { Delta = -120, Position = new Point(50 + 838 * .75, middleY) };
        surface.FakeWheel(wheelOut);
        Check(wheelOut.Handled && surface.IsFullView, "wheel down zooms out to full range");

        fit.FakeClick(); zoomIn.FakeClick(); before = surface.Viewport;
        down = Down(center, middleY); surface.FakeDown(down);
        var move = Move(center - 50, middleY, MouseButtonState.Pressed); surface.FakeMove(move);
        Check(down.Handled && move.Handled && surface.IsMouseCaptured && surface.Viewport.XMin > before.XMin,
            "captured left drag pans right in time");
        before = surface.Viewport; surface.FakeUp(Up(center - 50, middleY));
        Check(!surface.IsMouseCaptured && Near(before.XMin, surface.Viewport.XMin)
            && Near(before.XSpan, surface.Viewport.XSpan), "drag release does not accidentally zoom");
        surface.FakeMove(Move(center - 100, middleY, MouseButtonState.Pressed));
        Check(Near(before.XMin, surface.Viewport.XMin), "release stops dragging");
        surface.FakeDown(Down(center, middleY)); surface.FakeLostCapture(); before = surface.Viewport;
        surface.FakeMove(Move(center - 100, middleY, MouseButtonState.Pressed));
        surface.FakeUp(Up(center - 100, middleY));
        Check(Near(before.XMin, surface.Viewport.XMin) && Near(before.XSpan, surface.Viewport.XSpan),
            "lost capture stops dragging and cancels click");
        fit.FakeClick(); zoomIn.FakeClick(); surface.FakeDown(Down(center, middleY));
        surface.FakeMove(Move(5, 5, MouseButtonState.Pressed)); before = surface.Viewport;
        surface.FakeUp(Up(5, 5));
        Check(!surface.IsMouseCaptured && Near(before.XMin, surface.Viewport.XMin)
            && Near(before.XSpan, surface.Viewport.XSpan), "release outside plot does not create a click or retain capture");
        fit.FakeClick(); surface.FakeDown(Down(center, middleY));
        surface.FakeMove(Move(center + 2, middleY + 2, MouseButtonState.Pressed));
        surface.FakeUp(Up(center + 2, middleY + 2));
        Check(surface.IsFullView, "small pointer jitter does not move or zoom");
        fit.FakeClick(); zoomIn.FakeClick(); before = surface.Viewport;
        surface.FakeDown(Down(center, middleY));
        surface.FakeMove(Move(center, middleY + 8, MouseButtonState.Pressed));
        surface.FakeUp(Up(center, middleY + 8));
        Check(Near(before.XMin, surface.Viewport.XMin) && Near(before.XSpan, surface.Viewport.XSpan)
            && surface.Viewport.YMin > before.YMin && state.Text.Contains("View moved."),
            "vertical left drag pans Y without changing X");
        fit.FakeClick(); before = surface.Viewport; surface.FakeDown(Down(center, middleY));
        surface.FakeUp(Up(center + 8, middleY));
        Check(Near(surface.Viewport.XSpan, before.XSpan) && surface.Viewport.XMin < before.XMin,
            "large release-only displacement pans instead of click-zooming");
        fit.FakeClick(); surface.FakeDown(Down(center, middleY));
        right = Down(center, middleY); surface.FakeRightDown(right);
        Check(!right.Handled && surface.IsFullView, "right click while left drag is pending is ignored");
        surface.FakeLostCapture();
        surface.CanCaptureMouse = false; down = Down(center, middleY); surface.FakeDown(down);
        surface.FakeUp(Up(center, middleY));
        Check(!down.Handled && surface.IsFullView && !surface.IsMouseCaptured, "failed mouse capture does not create a click");
        zoomIn.FakeClick();
        Check(Near(surface.Viewport.XSpan, .5), "zoom button works even when capture is unavailable");
        surface.CanCaptureMouse = true; fit.FakeClick();

        surface.FakeMove(Move(quarter, middleY, MouseButtonState.Released));
        double px, py;
        Check(surface.TryGetPointer(out px, out py) && Near(px, .25) && Near(py, 0)
            && pointer.Text.Contains("not a measurement"), "pointer readout uses viewport coordinates only");
        surface.FakeMove(Move(quarter, 10 + 438 * .25, MouseButtonState.Released));
        Check(surface.TryGetPointer(out px, out py) && Near(px, .25) && Near(py, .4), "pointer Y grows upward");
        surface.FakeMove(Move(quarter, middleY, MouseButtonState.Released));
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(ctx.PointerLines == 2 && !ctx.NonFinitePoint, "crosshair draws two finite pointer lines");
        zoomIn.FakeClick();
        Check(surface.TryGetPointer(out px, out py) && Near(px, .375) && pointer.Text.Contains("0.375"),
            "pointer readout follows zoomed viewport");
        surface.FakeLeave();
        Check(!surface.TryGetPointer(out px, out py) && pointer.Text.Contains("move over plot"), "pointer clears on mouse leave");
        surface.FakeMove(Move(quarter, middleY, MouseButtonState.Released));
        surface.FakeResize(910, 480);
        Check(!surface.TryGetPointer(out px, out py) && pointer.Text.Contains("move over plot"), "pointer clears after layout resize");
        surface.FakeResize(900, 480);
        fit.FakeClick();

        digital.FakeClick();
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        int cleanDigitalSegments = surface.DisplaySegmentCount;
        Check(state.Text.Contains("Digital CLEAN") && state.Text.Contains("no inserted gaps") && state.Text.Contains("17 samples"),
            "digital clean button and status");
        Check(ctx.AmberLines == cleanDigitalSegments && ctx.AmberLines > 16 && ctx.CyanLines == 0
            && ctx.ClipDepth == 0 && !ctx.NonFinitePoint, "digital clean event path");
        digitalGap.FakeClick();
        Check(state.Text.Contains("Digital TEST") && state.Text.Contains("intentional gaps")
            && surface.DisplaySegmentCount < cleanDigitalSegments && surface.IsFullView, "digital gap button and status");
        analogGap.FakeClick();
        Check(state.Text.Contains("Analog TEST") && state.Text.Contains("intentional peak")
            && state.Text.Contains("0.45–0.49") && surface.DisplaySegmentCount < 1024, "analog test peak and gap are clearly labelled");
        analog.FakeClick();
        Check(state.Text.Contains("Analog CLEAN") && state.Text.Contains("no inserted peak or gaps")
            && surface.DisplaySegmentCount == 1024 && surface.IsFullView, "analog clean button restores uninterrupted fixture");
        surface.FakeDown(Down(center, middleY));
        digitalGap.FakeClick(); before = surface.Viewport; surface.FakeUp(Up(center, middleY));
        Check(!surface.IsMouseCaptured && Near(before.XSpan, surface.Viewport.XSpan) && surface.IsFullView,
            "switching fixture cancels pending mouse click");
        analog.FakeClick(); before = surface.Viewport;
        bool badViewRefused = false;
        try { surface.SetTrace(ChartLabSamples.AnalogClean(), 0, 0); }
        catch (ArgumentException) { badViewRefused = true; }
        Check(badViewRefused && Near(before.XMin, surface.Viewport.XMin) && Near(before.XMax, surface.Viewport.XMax),
            "bad view does not publish new state");
        bool refused = false;
        var extreme = new NativeTrace(new[] { -1000000000.0, 1000000000.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep);
        try { surface.SetTrace(extreme, -1e-9, 1e-9); }
        catch (ArgumentException) { refused = true; }
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(refused && Near(before.XMin, surface.Viewport.XMin) && Near(before.XMax, surface.Viewport.XMax)
            && ctx.CyanLines == 1024 && ctx.AmberLines == 0, "failed projection preserves prior view and trace atomically");
        bool stress = true;
        for (int i = 0; i < 100; i++)
        {
            zoomIn.FakeClick(); panRight.FakeClick(); panLeft.FakeClick(); fit.FakeClick();
            stress &= surface.IsFullView && surface.Viewport.IsValid && surface.DisplaySegmentCount == 1024;
        }
        Check(stress, "100 zoom-pan-fit cycles preserve full clean fixture");
        for (int i = 0; i < 50; i++) zoomIn.FakeClick();
        Check(surface.Viewport.IsValid && Near(surface.Viewport.XSpan, .0001) && state.Text.Contains("Maximum zoom reached"),
            "repeated zoom stops at a finite lower limit");
        fit.FakeClick();
        Check(surface.IsFullView && surface.DisplaySegmentCount == 1024, "Fit restores full view after zoom limit");
        // Multi-series integration: actual handlers and drawing commands,
        // observed through fake WPF objects (not a Windows layout test).
        var pairButton = FindButton(all, "Analog A+B");
        var lanesButton = FindButton(all, "16 lanes");
        var lanesGapButton = FindButton(all, "16 lanes + gap");
        Check(pairButton != null && lanesButton != null && lanesGapButton != null,
            "multi-series synthetic datasets are reachable");
        if (pairButton == null || lanesButton == null || lanesGapButton == null) return 1;
        pairButton.FakeClick();
        var first = FindButton(all, "A only"); var second = FindButton(all, "B only"); var allGroup = FindButton(all, "A + B");
        Check(first != null && second != null && allGroup != null && first.IsEnabled && second.IsEnabled && allGroup.IsEnabled
            && surface.SeriesCount == 2 && surface.VisibleMask == 3 && state.Text.Contains("2050 samples")
            && state.Text.Contains("2/2 series"), "pair loads with labelled, enabled visibility controls");
        if (first == null || second == null || allGroup == null) return 1;
        var legendA = all.Find(x => x is TextBlock && ((TextBlock)x).Text == "● A") as TextBlock;
        var legendB = all.Find(x => x is TextBlock && ((TextBlock)x).Text == "● B") as TextBlock;
        var brushA = legendA == null ? null : legendA.Foreground as SolidColorBrush;
        var brushB = legendB == null ? null : legendB.Foreground as SolidColorBrush;
        Check(brushA != null && brushA.Color.R == 0x57 && brushA.Color.G == 0xD5
            && brushB != null && brushB.Color.R == 0xB7 && brushB.Color.G == 0xE8,
            "separate legend chips match the A and B trace colors");
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        int lime = ctx.Lines.FindAll(l => l.Color.R == 0xB7 && l.Color.G == 0xE8).Count;
        Check(ctx.CyanLines == 1024 && lime == 1024 && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "two distinct analog colors project over a shared scale");
        zoomIn.FakeClick(); before = surface.Viewport;
        first.FakeClick();
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        lime = ctx.Lines.FindAll(l => l.Color.R == 0xB7 && l.Color.G == 0xE8).Count;
        Check(surface.VisibleMask == 1 && surface.VisibleSeriesCount == 1 && ctx.CyanLines > 0 && lime == 0
            && Near(surface.Viewport.XMin, before.XMin) && Near(surface.Viewport.XMax, before.XMax)
            && state.Text.Contains("1/2 series") && legendA.Text == "● A" && legendB.Text == "○ B (hidden)",
            "A only hides B without changing zoom and marks it in the legend");
        second.FakeClick(); ctx = new DrawingContext(); surface.FakeRender(ctx);
        lime = ctx.Lines.FindAll(l => l.Color.R == 0xB7 && l.Color.G == 0xE8).Count;
        Check(surface.VisibleMask == 2 && ctx.CyanLines == 0 && lime > 0 && Near(surface.Viewport.XSpan, before.XSpan)
            && legendA.Text == "○ A (hidden)" && legendB.Text == "● B",
            "B only retains its color and existing viewport and marks A hidden");
        allGroup.FakeClick();
        Check(surface.VisibleMask == 3 && surface.VisibleSeriesCount == 2 && Near(surface.Viewport.XSpan, before.XSpan),
            "pair visibility restores both without refitting");
        int oldCount = surface.DisplaySegmentCount;
        Check(!surface.SetVisibleMask(4) && surface.VisibleMask == 3 && surface.DisplaySegmentCount == oldCount
            && Near(surface.Viewport.XMin, before.XMin), "invalid mask leaves pair geometry and view intact");

        lanesButton.FakeClick();
        first = FindButton(all, "L01–L08"); second = FindButton(all, "L09–L16"); allGroup = FindButton(all, "All lanes");
        Check(first != null && second != null && allGroup != null && first.IsEnabled && surface.VisibleMask == 0xFFFF
            && surface.SeriesCount == 16 && state.Text.Contains("2064 samples") && state.Text.Contains("16/16 series")
            && surface.IsFullView, "16 clean synthetic lanes are loaded at full range");
        if (first == null || second == null || allGroup == null) return 1;
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(ctx.Texts.Contains("L01") && ctx.Texts.Contains("L08") && ctx.Texts.Contains("L09") && ctx.Texts.Contains("L16")
            && ctx.ClipDepth == 0 && !ctx.NonFinitePoint, "all bank labels appear at roomy fake size");
        var document = ChartLabSamples.DigitalLanes(false);
        var expected = NativeDocumentProjection.Build(document, surface.Viewport, 0xFFFF);
        var traceLines = ctx.Lines.FindAll(l => (l.Color.R == 0xEC && l.Color.G == 0xB0)
            || (l.Color.R == 0x7C && l.Color.G == 0xC9) || (l.Color.R == 0xB7 && l.Color.G == 0xE8)
            || (l.Color.R == 0xD5 && l.Color.G == 0xA5));
        bool correctRows = traceLines.Count == expected.TotalSegments;
        int line = 0;
        for (int row = 0; row < expected.Count && correctRows; row++)
        {
            var layer = expected.LayerAt(row);
            byte[] reds = { 0xEC, 0x7C, 0xB7, 0xD5 };
            for (int i = 0; i < layer.Count; i++, line++)
            {
                NativeSegment seg = layer.SegmentAt(i); var actual = traceLines[line];
                double top = 10 + row * 438.0 / 16, height = 438.0 / 16;
                correctRows &= actual.Color.R == reds[row % 4]
                    && Near(actual.Start.X, 50 + seg.X0 * 838) && Near(actual.End.X, 50 + seg.X1 * 838)
                    && Near(actual.Start.Y, top + (1 - seg.Y0) * height)
                    && Near(actual.End.Y, top + (1 - seg.Y1) * height);
            }
        }
        Check(correctRows && line == traceLines.Count, "every 16-lane draw command maps to the correct row and series color");
        surface.FakeMove(Move(quarter, 10 + 438.0 / 32, MouseButtonState.Released));
        double time; string laneName;
        Check(surface.TryGetPointerTime(out time) && surface.TryGetPointerLane(out laneName) && laneName == "L01"
            && !surface.TryGetPointer(out px, out py) && double.IsNaN(px) && double.IsNaN(py) && pointer.Text.Contains("L01")
            && pointer.Text.Contains("not a measurement") && !pointer.Text.Contains(", Y "),
            "digital pointer reports time and lane, never a fabricated voltage");
        zoomIn.FakeClick(); before = surface.Viewport;
        first.FakeClick();
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(surface.VisibleMask == 0x00FF && surface.VisibleSeriesCount == 8
            && Near(before.XMin, surface.Viewport.XMin) && Near(before.XMax, surface.Viewport.XMax)
            && ctx.Texts.Contains("L01") && ctx.Texts.Contains("L08") && !ctx.Texts.Contains("L09")
            && state.Text.Contains("8/16 series"), "first bank preserves zoom and shows only L01–L08");
        second.FakeClick();
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(surface.VisibleMask == 0xFF00 && surface.VisibleSeriesCount == 8
            && Near(before.XMin, surface.Viewport.XMin) && Near(before.XMax, surface.Viewport.XMax)
            && ctx.Texts.Contains("L09") && ctx.Texts.Contains("L16") && !ctx.Texts.Contains("L01")
            && surface.TryGetPointerLane(out laneName) && laneName == "L09" && pointer.Text.Contains("L09"),
            "second bank retains identity, pointer row and zoom");
        Check(surface.SetVisibleMask(0) && surface.VisibleSeriesCount == 0 && surface.DisplaySegmentCount == 0
            && !surface.TryGetPointerLane(out laneName) && pointer.Text.Contains("no visible lane")
            && Near(before.XSpan, surface.Viewport.XSpan), "empty digital selection has no lane value or geometry");
        allGroup.FakeClick();
        Check(surface.VisibleMask == 0xFFFF && surface.VisibleSeriesCount == 16 && Near(before.XSpan, surface.Viewport.XSpan),
            "all lanes restore without changing zoom");
        lanesGapButton.FakeClick();
        Check(surface.IsFullView && surface.VisibleMask == 0xFFFF && state.Text.Contains("L08 missing 0.37–0.45")
            && state.Text.Contains("break near 0.75"), "intentional lane gap is explicitly identified");
        var gapDocument = ChartLabSamples.DigitalLanes(true);
        var gapProjection = NativeDocumentProjection.Build(gapDocument, gapDocument.Fit, 0xFFFF);
        Check(surface.DisplaySegmentCount == gapProjection.TotalSegments, "gap fixture renders its actual multi-lane geometry");
        surface.FakeDown(Down(center, middleY));
        pairButton.FakeClick(); before = surface.Viewport; surface.FakeUp(Up(center, middleY));
        Check(!surface.IsMouseCaptured && surface.IsFullView && surface.SeriesCount == 2
            && Near(before.XSpan, surface.Viewport.XSpan), "switching documents cancels pending drag safely");
        var safe = new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 0.0 }, null, NativeTraceMode.Analog);
        var bad = new NativeTrace(new[] { 0.0, 1.0 }, new[] { -1.0, 1.0 }, null, NativeTraceMode.Analog);
        var unsafeDoc = new NativeChartDocument(NativeChartLayout.AnalogOverlay,
            new[] { new NativeChartSeries("safe", safe), new NativeChartSeries("bad", bad) }, -1e-9, 1e-9);
        oldCount = surface.DisplaySegmentCount; before = surface.Viewport; refused = false;
        try { surface.SetDocument(unsafeDoc); } catch (ArgumentException) { refused = true; }
        Check(refused && surface.SeriesCount == 2 && surface.VisibleMask == 3 && surface.DisplaySegmentCount == oldCount
            && Near(surface.Viewport.XMin, before.XMin) && Near(surface.Viewport.YSpan, before.YSpan),
            "late-layer projection refusal leaves previous document, geometry and viewport intact");
        surface.FakeMove(Move(quarter, middleY, MouseButtonState.Released));
        bool callbackSeen = false, callbackConsistent = false;
        EventHandler observePointer = delegate
        {
            double ignored;
            callbackSeen = true;
            callbackConsistent = surface.SeriesCount == 1 && surface.VisibleMask == 1 && surface.DisplaySegmentCount == 1024
                && surface.Layout == NativeChartLayout.AnalogOverlay && Near(surface.Viewport.YSpan, 1.6)
                && !surface.TryGetPointerTime(out ignored);
        };
        surface.PointerChanged += observePointer;
        analog.FakeClick();
        surface.PointerChanged -= observePointer;
        Check(!surface.TryGetPointerTime(out time) && pointer.Text.Contains("move over plot"),
            "switching documents clears a potentially stale plot-relative pointer");
        Check(callbackSeen && callbackConsistent, "pointer callback sees one complete new document, view and geometry");
        Check(FindButton(all, "First group") != null && !FindButton(all, "First group").IsEnabled
            && surface.VisibleMask == 1 && state.Text.Contains("Analog CLEAN"), "single-series selection disables grouping");
        var longNameDoc = new NativeChartDocument(NativeChartLayout.DigitalLanes,
            new[] { new NativeChartSeries("WWWWWWWWWWWW", new NativeTrace(new[] { 0.0, 1.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep)),
                    new NativeChartSeries("L2", new NativeTrace(new[] { 0.0, 1.0 }, new[] { 1.0, 0.0 }, null, NativeTraceMode.DigitalStep)) }, -.2, 1.2);
        surface.SetDocument(longNameDoc);
        surface.FakeMove(Move(132 + (900 - 132 - 12) * .25, middleY, MouseButtonState.Released));
        Check(surface.TryGetPointerTime(out time) && Near(time, .25), "long lane labels receive a wider plot gutter");
        before = surface.Viewport;
        Check(surface.SetVisibleMask(2) && surface.TryGetPointerTime(out time) && Near(time, .25)
            && Near(before.XSpan, surface.Viewport.XSpan), "hiding a long label does not move plot or pointer coordinates");
        analog.FakeClick();
        DenseUiTests(all, surface, state, pointer);
        GestureUiTests(all, surface, state, pointer);
        CursorUiTests(all, surface, state);
        DisplayUiTests(all, surface, state);
        XyUiTests(all, surface, state, pointer);
        XySelectionUiTests(all, surface);
        XyDensityUiTests(all, surface, state);
        XyTrailUiTests(all, surface, state);
        XyAspectUiTests(all, surface, state);
        PersistenceUiTests(all, surface, state);
        PersistencePlaybackUiTests();
        PersistenceControlUiTests();
        PersistenceSelectionUiTests();
        PersistenceOverlayUiTests();
        EditorUiTests();
        EditorDrawUiTests();
        RenderBatchUiTests();
        ChromeUiTests();
        RibbonUiTests();
        LaneMarkUiTests();
        EditorHistoryUiTests();
        EditorTransformUiTests();
        EditorBaselineUiTests();
        FrequencyUiTests();
        SpectrumBinInspectionUiTests();
        SpectrumBinCenterUiTests();
        ComputedSpectrumUiTests();
        FilterResponseUiTests();
        FilterStickyUiTests();
        FilterPreviewUiTests();
        FilterAppearanceUiTests();
        FilterSelectionSyncUiTests();
        TimeAxisTitleUiTests();
        TimePreviewUiTests();
        ArbEditorNativeUiTests();
        MsoNativeUiTests();
        LogicNativeUiTests();
        SignalLabTimeUiTests();
        FilterDesignerPreviewUiTests(); FftSpectrumNativeUiTests();
        FilterDesignerAtomicUiTests();
        PagedSpectrumUiTests();
        StftOwnershipUiTests();
        RobotUiTests();
        RobotVisualUiTests();
        RobotPoseInputUiTests();
        RobotGestureUiTests();
        ManualCard411UiTests();
        ManualCard418UiTests();
        ManualCard424UiTests();
        KaiserSpectrumUiTests();
        ComputedStftUiTests();
        StftHopUiTests();
        EncoderPreviewUiTests();
        DecoderComparisonUiTests();
        DecoderWordFrameUiTests();
        I2cWordFrameUiTests();
        ComputedStftMeshUiTests();
        MeshUiTests();
        MeshAxesUiTests();
        MeshVertexUiTests();
        MeshVertexHitUiTests();
        MeshNeighborUiTests();
        MeshDirectionUiTests();
        MeshGestureUiTests();
        SpectrumBarUiTests();
        HeatmapUiTests();
        HeatmapSelectionNavigationUiTests();
        HeatmapCellFitUiTests();
        HeatmapSliceUiTests();
        ProtocolGuideUiTests();
        FrameGroupMemberUiTests();
        BitInspectionUiTests();
        BitNavigationUiTests();
        BitHighlightUiTests();
        BitFitUiTests();
        FrameNavigationUiTests();
        FrameHighlightUiTests();
        FrameInspectUiTests();
        MarkerHighlightUiTests();
        CursorViewportClipUiTests();
        CursorCoverageUiTests();
        ProtocolBitSnapUiTests();
        surface.ActualWidth = 40; surface.ActualHeight = 30;
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(ctx.Rectangles == 1 && ctx.CyanLines == 0, "too-small plot safely skips geometry");
        Console.WriteLine("SYNTHETIC WPF-STUB LAB PROBE: " + _pass + " passed / " + _fail + " failed");
        Console.WriteLine("Fake WPF event/layout objects; not actual Windows/WPF rendering.");
        return _fail == 0 ? 0 : 1;
    }
}
