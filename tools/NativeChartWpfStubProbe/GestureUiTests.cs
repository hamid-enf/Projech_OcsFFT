// Actual event handlers exercised with fake WPF, not a Windows rendering test.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static MouseButtonEventArgs RightDown(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), RightButton = MouseButtonState.Pressed }; }
    private static MouseButtonEventArgs RightUp(double x, double y)
    { return new MouseButtonEventArgs { Position = new Point(x, y), RightButton = MouseButtonState.Released }; }
    private static MouseEventArgs RightMove(double x, double y)
    { return new MouseEventArgs { Position = new Point(x, y), RightButton = MouseButtonState.Pressed }; }

    private static void GestureUiTests(List<UIElement> all, NativeChartSurface surface, TextBlock state, TextBlock pointer)
    {
        Button analog = FindButton(all, "Analog clean"), fit = FindButton(all, "Fit view"), lanes = FindButton(all, "16 lanes");
        surface.FakeResize(900, 480); analog.FakeClick();
        const double x = 469, y = 229, width = 838, height = 438;
        NativeViewport before = surface.Viewport;
        surface.FakeDown(Down(x, y));
        surface.FakeMove(Move(x + 83.8, y + 43.8, MouseButtonState.Pressed));
        surface.FakeUp(Up(x + 83.8, y + 43.8));
        Check(Near(surface.Viewport.XMin, before.XMin - .1 * before.XSpan)
            && Near(surface.Viewport.YMin, before.YMin + .1 * before.YSpan)
            && Near(surface.Viewport.XSpan, before.XSpan) && Near(surface.Viewport.YSpan, before.YSpan),
            "left diagonal drag pans X and Y from press view");
        var doubleClick = Down(x, y); doubleClick.ClickCount = 2; surface.FakeDown(doubleClick);
        Check(doubleClick.Handled && surface.IsFullView && !surface.IsMouseCaptured, "double left click fits both axes");

        before = surface.Viewport;
        surface.FakeDown(Down(x, y)); surface.FakeMove(Move(x + 40, y + 10, MouseButtonState.Pressed));
        surface.FakeUp(Up(x + 83.8, y + 43.8));
        Check(Near(surface.Viewport.XMin, before.XMin - .1 * before.XSpan)
            && Near(surface.Viewport.YMin, before.YMin + .1 * before.YSpan),
            "left pan uses release coordinates after a coalesced final move");
        fit.FakeClick(); before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeRightUp(RightUp(x + 120, y - 120));
        Check(Near(surface.Viewport.XSpan, before.XSpan * Math.Exp(-.5))
            && Near(surface.Viewport.YSpan, before.YSpan * Math.Exp(-.5)),
            "right zoom uses release coordinates even without intermediate move");
        fit.FakeClick();

        before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y));
        surface.FakeMove(RightMove(x + 120, y - 120));
        double factor = Math.Exp(-.5);
        Check(Near(surface.Viewport.XSpan, before.XSpan * factor)
            && Near(surface.Viewport.YSpan, before.YSpan * factor)
            && Near(surface.Viewport.XMin + .5 * surface.Viewport.XSpan, .5)
            && Near(surface.Viewport.YMin + .5 * surface.Viewport.YSpan, 0),
            "right/up drag zooms both axes in about initial cursor");
        before = surface.Viewport;
        surface.FakeRightUp(RightUp(x + 120, y - 120));
        Check(!surface.IsMouseCaptured && Near(before.XSpan, surface.Viewport.XSpan)
            && Near(before.YSpan, surface.Viewport.YSpan), "right drag release has no extra click zoom");
        fit.FakeClick(); before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y));
        surface.FakeMove(RightMove(x - 120, y + 120));
        surface.FakeRightUp(RightUp(x - 120, y + 120));
        factor = Math.Exp(.5);
        Check(Near(surface.Viewport.XSpan, before.XSpan * factor)
            && Near(surface.Viewport.YSpan, before.YSpan * factor)
            && surface.Viewport.XMin < 0 && surface.Viewport.YMin < -.8,
            "left/down right drag zooms out beyond full fit");
        fit.FakeClick(); before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x + 120, y));
        surface.FakeRightUp(RightUp(x + 120, y));
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YMin == before.YMin
            && surface.Viewport.YMax == before.YMax, "horizontal right drag leaves Y exact");
        fit.FakeClick(); before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x, y - 120));
        surface.FakeRightUp(RightUp(x, y - 120));
        Check(surface.Viewport.YSpan < before.YSpan && surface.Viewport.XMin == before.XMin
            && surface.Viewport.XMax == before.XMax, "vertical right drag leaves X exact");
        fit.FakeClick();
        // Right drag uses the starting cursor, not the centre or current cursor.
        double qx = 50 + .25 * width, qy = 10 + .75 * height;
        before = surface.Viewport;
        surface.FakeRightDown(RightDown(qx, qy)); surface.FakeMove(RightMove(qx + 100, qy - 100));
        surface.FakeRightUp(RightUp(qx + 100, qy - 100));
        Check(Near(before.XMin + .25 * before.XSpan, surface.Viewport.XMin + .25 * surface.Viewport.XSpan)
            && Near(before.YMin + .25 * before.YSpan, surface.Viewport.YMin + .25 * surface.Viewport.YSpan),
            "off-centre zoom keeps X and Y under press anchor");
        fit.FakeClick();
        surface.FakeRightDown(RightDown(x, y)); surface.FakeUp(Up(x, y));
        Check(surface.IsMouseCaptured, "other button release cannot end active gesture");
        surface.FakeMove(new MouseEventArgs { Position = new Point(x + 100, y), RightButton = MouseButtonState.Released });
        Check(!surface.IsMouseCaptured && surface.IsFullView, "missing pressed button cancels stale capture");
        surface.FakeRightDown(RightDown(x, y)); surface.FakeLostCapture();
        surface.FakeMove(RightMove(x + 100, y - 100));
        Check(surface.IsFullView && !surface.IsMouseCaptured, "lost right capture cannot continue zoom");
        surface.CanCaptureMouse = false; var failed = RightDown(x, y); surface.FakeRightDown(failed);
        Check(!failed.Handled && surface.IsFullView && !surface.IsMouseCaptured, "failed right capture leaves view unchanged");
        surface.CanCaptureMouse = true;

        lanes.FakeClick(); before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeRightUp(RightUp(x, y - 240));
        Check(surface.HasLaneWindow && Near(surface.LaneWindow.Span, 16 * Math.Exp(-1))
            && surface.Viewport.YMin == before.YMin && surface.Viewport.YMax == before.YMax,
            "digital rows use release-only zoom without changing level scale");
        fit.FakeClick(); before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x, y - 240));
        surface.FakeRightUp(RightUp(x, y - 240));
        double expectedSpan = 16 * Math.Exp(-1);
        Check(surface.HasLaneWindow && Near(surface.LaneWindow.Span, expectedSpan)
            && Near(surface.LaneWindow.Start, (16 - expectedSpan) / 2)
            && surface.Viewport.YMin == before.YMin && surface.Viewport.YMax == before.YMax
            && state.Text.Contains("rows "), "digital right drag zooms rows, not per-lane levels");
        var ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(ctx.Texts.Contains("L06") && ctx.Texts.Contains("L11") && !ctx.Texts.Contains("L05")
            && !ctx.Texts.Contains("L12") && ctx.ClipDepth == 0 && !ctx.NonFinitePoint,
            "zoomed digital row labels match visible lanes and clips are balanced");
        surface.FakeMove(Move(x, 11, MouseButtonState.Released));
        string lane; double value, time;
        Check(surface.TryGetPointerLane(out lane) && lane == "L06" && pointer.Text.Contains("L06")
            && !surface.TryGetPointer(out time, out value), "pointer maps through digital row window without inventing values");
        double laneStart = surface.LaneWindow.Start;
        surface.FakeDown(Down(x, y)); surface.FakeMove(Move(x, y - 120, MouseButtonState.Pressed));
        surface.FakeUp(Up(x, y - 120));
        Check(surface.LaneWindow.Start > laneStart && Near(surface.LaneWindow.Span, expectedSpan)
            && surface.Viewport.YMin == before.YMin && surface.Viewport.YMax == before.YMax,
            "left vertical drag moves digital rows, leaving signal levels unchanged");
        fit.FakeClick();
        surface.FakeRightDown(RightDown(x, y));
        surface.FakeMove(RightMove(x, y + 240 * Math.Log(.25)));
        surface.FakeRightUp(RightUp(x, y + 240 * Math.Log(.25)));
        surface.FakeMove(Move(x, 448, MouseButtonState.Released));
        Check(Near(surface.LaneWindow.Start, 6) && Near(surface.LaneWindow.Span, 4)
            && surface.TryGetPointerLane(out lane) && lane == "L10",
            "bottom boundary selects last visible row, not the next offscreen row");
        surface.FakeDown(Down(x, y));
        Check(surface.SetVisibleMask(0xFF00) && !surface.IsMouseCaptured
            && surface.VisibleSeriesCount == 8 && surface.LaneWindow.Start + surface.LaneWindow.Span <= 8,
            "bank switch cancels gesture and clamps row window atomically");
        fit.FakeClick();
        Check(surface.IsFullView && Near(surface.LaneWindow.Start, 0) && Near(surface.LaneWindow.Span, 8),
            "fit restores all selected digital rows");

        // A single digital lane is still a row, not an analog voltage axis.
        // Also keep the level scale fixed while every digital lane is hidden.
        Button digital = FindButton(all, "Digital clean"); digital.FakeClick();
        before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x, y - 120));
        surface.FakeRightUp(RightUp(x, y - 120));
        Check(surface.HasLaneWindow && Near(surface.LaneWindow.Start, 0) && Near(surface.LaneWindow.Span, 1)
            && surface.Viewport.XMin == before.XMin && surface.Viewport.XMax == before.XMax
            && surface.Viewport.YMin == before.YMin && surface.Viewport.YMax == before.YMax,
            "single digital lane vertical zoom keeps 0/1 level scale fixed");
        fit.FakeClick(); before = surface.Viewport;
        surface.FakeDown(Down(x, y)); surface.FakeMove(Move(x, y - 80, MouseButtonState.Pressed));
        surface.FakeUp(Up(x, y - 80));
        Check(surface.Viewport.YMin == before.YMin && surface.Viewport.YMax == before.YMax
            && Near(surface.LaneWindow.Start, 0) && Near(surface.LaneWindow.Span, 1),
            "single digital lane vertical pan keeps row and levels fixed");
        fit.FakeClick(); before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x + 80, y - 80));
        surface.FakeRightUp(RightUp(x + 80, y - 80));
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YMin == before.YMin
            && surface.Viewport.YMax == before.YMax && Near(surface.LaneWindow.Span, 1),
            "single digital diagonal zoom changes time only");
        surface.FakeMove(Move(x, y, MouseButtonState.Released));
        Check(surface.TryGetPointerLane(out lane) && lane == "D" && !surface.TryGetPointer(out time, out value)
            && pointer.Text.Contains("D"), "single digital pointer reports lane, not a vertical level");
        Check(surface.SetVisibleMask(0) && !surface.HasLaneWindow, "single digital row can be hidden");
        surface.FakeMove(Move(x, y, MouseButtonState.Released));
        Check(!surface.TryGetPointerLane(out lane) && pointer.Text.Contains("no visible lane")
            && state.Text.Contains("no visible lanes") && !state.Text.Contains(" · Y ")
            && !surface.TryGetPointer(out time, out value), "hidden digital status and pointer do not invent a row or level");
        before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); surface.FakeMove(RightMove(x + 80, y - 80));
        surface.FakeRightUp(RightUp(x + 80, y - 80));
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YMin == before.YMin
            && surface.Viewport.YMax == before.YMax && surface.SetVisibleMask(1)
            && surface.HasLaneWindow && Near(surface.LaneWindow.Span, 1),
            "hidden digital lane keeps level scale fixed while time still zooms and can reappear");
        lanes.FakeClick(); surface.SetVisibleMask(0); before = surface.Viewport;
        surface.FakeDown(Down(x, y)); surface.FakeMove(Move(x - 80, y + 80, MouseButtonState.Pressed));
        surface.FakeUp(Up(x - 80, y + 80));
        Check(surface.Viewport.XMin > before.XMin && surface.Viewport.YMin == before.YMin
            && surface.Viewport.YMax == before.YMax && surface.SetVisibleMask(1)
            && surface.HasLaneWindow && Near(surface.LaneWindow.Span, 1),
            "all hidden digital rows keep level scale fixed while time still pans and a row can reappear");
        analog.FakeClick(); fit.FakeClick();
        // Notifications are public callbacks and may synchronously cancel a
        // gesture and start another one. The old input event must not finish,
        // move, or mark the last position of the replacement gesture.
        bool replaced = false;
        EventHandler replaceDuringRelease = delegate
        {
            if (replaced) return;
            replaced = true; surface.Fit(); surface.FakeDown(Down(x, y));
        };
        surface.ViewportChanged += replaceDuringRelease;
        surface.FakeDown(Down(x - 100, y)); surface.FakeUp(Up(x - 60, y));
        surface.ViewportChanged -= replaceDuringRelease;
        Check(replaced && surface.IsMouseCaptured && surface.IsFullView,
            "reentrant release cannot end a newly captured gesture");
        surface.FakeUp(Up(x, y)); fit.FakeClick();

        replaced = false;
        EventHandler replaceDuringMove = delegate
        {
            if (replaced) return;
            replaced = true; surface.Fit(); surface.FakeDown(Down(x, y));
        };
        surface.ViewportChanged += replaceDuringMove;
        surface.FakeDown(Down(x - 100, y)); surface.FakeMove(Move(x - 50, y, MouseButtonState.Pressed));
        surface.ViewportChanged -= replaceDuringMove;
        before = surface.Viewport;
        bool capturedReplacement = replaced && surface.IsMouseCaptured && surface.IsFullView;
        surface.FakeUp(Up(x - 50, y));
        Check(capturedReplacement && !surface.IsMouseCaptured
            && Near(surface.Viewport.XMin, before.XMin + 50.0 / width * before.XSpan),
            "reentrant move cannot overwrite the replacement gesture's release endpoint");
        fit.FakeClick();

        replaced = false;
        EventHandler replaceDuringPointer = delegate
        {
            if (replaced) return;
            replaced = true; surface.Fit(); surface.FakeDown(Down(x, y));
        };
        surface.PointerChanged += replaceDuringPointer;
        surface.FakeDown(Down(x - 100, y)); surface.FakeMove(Move(x - 50, y, MouseButtonState.Pressed));
        surface.PointerChanged -= replaceDuringPointer;
        Check(replaced && surface.IsMouseCaptured && surface.IsFullView,
            "reentrant pointer notification cannot apply the old move to a new gesture");
        surface.FakeUp(Up(x, y)); fit.FakeClick();
    }
}
