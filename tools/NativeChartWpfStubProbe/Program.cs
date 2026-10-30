// Executes the actual lab window and chart handlers with synthetic WPF types.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static class Program
{
    private static int _pass, _fail;
    private static void Check(bool condition, string name)
    { if (condition) _pass++; else { _fail++; Console.WriteLine("FAIL: " + name); } }
    private static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-9; }

    private static void Collect(UIElement node, List<UIElement> found)
    {
        found.Add(node);
        var grid = node as Grid;
        if (grid != null) foreach (UIElement child in grid.Children) Collect(child, found);
        var stack = node as StackPanel;
        if (stack != null) foreach (UIElement child in stack.Children) Collect(child, found);
        var wrap = node as WrapPanel;
        if (wrap != null) foreach (UIElement child in wrap.Children) Collect(child, found);
    }

    public static int Main()
    {
        object icon = new object();
        Application.Current = new Application { MainWindow = new Window { Icon = icon } };
        var window = new NativeChartLabWindow();
        var all = new List<UIElement>();
        Collect((UIElement)window.Content, all);
        var surface = all.Find(x => x is NativeChartSurface) as NativeChartSurface;
        var analog = all.Find(x => x is Button && ((Button)x).Content.ToString() == "Analog + gap") as Button;
        var digital = all.Find(x => x is Button && ((Button)x).Content.ToString() == "Digital + gap") as Button;
        var fit = all.Find(x => x is Button && ((Button)x).Content.ToString() == "Fit view") as Button;
        var header = all.Find(x => x is TextBlock && ((TextBlock)x).Text != null
            && ((TextBlock)x).Text.Contains("SYNTHETIC DATA ONLY")) as TextBlock;
        var state = all.Find(x => x is TextBlock && ((TextBlock)x).Text != null
            && ((TextBlock)x).Text.Contains("Analog: sine")) as TextBlock;
        Check(window.Title.Contains("Experimental") && ReferenceEquals(window.Icon, icon), "lab title and inherited icon");
        Check(surface != null && analog != null && digital != null && fit != null, "surface and all buttons exist");
        Check(header != null && state != null && state.Text.Contains("1025 samples"), "synthetic label and initial status");
        Check(surface != null && Near(surface.Viewport.XMin, 0) && Near(surface.Viewport.XMax, 1), "initial analog fit");
        if (surface == null || analog == null || digital == null || fit == null || state == null) return 1;
        var ctx = new DrawingContext();
        surface.FakeRender(ctx);
        Check(ctx.CyanLines > 900 && ctx.AmberLines == 0 && ctx.Labels == 10 && ctx.ClipDepth == 0 && !ctx.NonFinitePoint,
            "analog event path draws finite segments, labels and balanced clip");

        digital.FakeClick();
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(state.Text.Contains("Digital: explicit steps and gaps") && state.Text.Contains("17 samples"), "digital button and status");
        Check(ctx.AmberLines > 0 && ctx.CyanLines == 0 && ctx.ClipDepth == 0 && !ctx.NonFinitePoint, "digital event path");
        var wheel = new MouseWheelEventArgs { Delta = 120, Position = new Point(500, 200) };
        surface.FakeWheel(wheel);
        Check(wheel.Handled && surface.Viewport.XSpan < 1 && surface.Viewport.XMin > 0 && surface.Viewport.XMax < 1,
            "wheel inside plot zooms around pointer");
        Check(state.Text.Contains("visible segments"), "viewport event updates visible status");
        var before = surface.Viewport;
        var outside = new MouseWheelEventArgs { Delta = 120, Position = new Point(5, 5) };
        surface.FakeWheel(outside);
        Check(!outside.Handled && Near(before.XMin, surface.Viewport.XMin), "wheel outside plot ignored");
        var down = new MouseButtonEventArgs { Position = new Point(500, 200), LeftButton = MouseButtonState.Pressed };
        surface.FakeDown(down);
        var move = new MouseEventArgs { Position = new Point(450, 200), LeftButton = MouseButtonState.Pressed };
        surface.FakeMove(move);
        Check(down.Handled && move.Handled && surface.IsMouseCaptured && surface.Viewport.XMin > before.XMin,
            "captured left drag pans right in time");
        surface.FakeUp(new MouseButtonEventArgs { Position = new Point(450, 200), LeftButton = MouseButtonState.Released });
        before = surface.Viewport;
        surface.FakeMove(new MouseEventArgs { Position = new Point(350, 200), LeftButton = MouseButtonState.Pressed });
        Check(!surface.IsMouseCaptured && Near(before.XMin, surface.Viewport.XMin), "release stops dragging");
        surface.FakeDown(new MouseButtonEventArgs { Position = new Point(500, 200), LeftButton = MouseButtonState.Pressed });
        surface.FakeLostCapture(); before = surface.Viewport;
        surface.FakeMove(new MouseEventArgs { Position = new Point(350, 200), LeftButton = MouseButtonState.Pressed });
        Check(Near(before.XMin, surface.Viewport.XMin), "lost capture stops dragging");
        fit.FakeClick();
        Check(Near(surface.Viewport.XMin, 0) && Near(surface.Viewport.XMax, 1), "Fit restores full view");
        analog.FakeClick();
        Check(state.Text.Contains("Analog: sine") && state.Text.Contains("1025 samples"), "analog button restores fixture");
        before = surface.Viewport;
        try { surface.SetTrace(ChartLabSamples.Analog(), 0, 0); }
        catch (ArgumentException) { }
        Check(Near(before.XMin, surface.Viewport.XMin) && Near(before.XMax, surface.Viewport.XMax), "bad view does not publish new state");
        bool refused = false;
        var extreme = new NativeTrace(new[] { -1000000000.0, 1000000000.0 }, new[] { 0.0, 1.0 }, null, NativeTraceMode.DigitalStep);
        try { surface.SetTrace(extreme, -1e-9, 1e-9); }
        catch (ArgumentException) { refused = true; }
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(refused && Near(before.XMin, surface.Viewport.XMin) && Near(before.XMax, surface.Viewport.XMax)
            && ctx.CyanLines > 900 && ctx.AmberLines == 0, "failed projection preserves prior view and trace atomically");
        surface.ActualWidth = 40; surface.ActualHeight = 30;
        ctx = new DrawingContext(); surface.FakeRender(ctx);
        Check(ctx.Rectangles == 1 && ctx.CyanLines == 0, "too-small plot safely skips geometry");
        Console.WriteLine("SYNTHETIC WPF-STUB LAB PROBE: " + _pass + " passed / " + _fail + " failed");
        Console.WriteLine("Fake WPF event/layout objects; not actual Windows/WPF rendering.");
        return _fail == 0 ? 0 : 1;
    }
}
