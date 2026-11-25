// Deterministic host clock and fake dispatcher; no real timer or WPF execution.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void PersistencePlaybackUiTests()
    {
        double now = 10;
        var window = new NativeChartLabWindow(() => now);
        var timer = DispatcherTimer.LastCreated;
        var all = new List<UIElement>(); Collect((UIElement)window.Content, all);
        var demo = FindButton(all, "Persistence TEST"); var analog = FindButton(all, "Analog clean");
        var surface = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var state = all.Find(element => element is TextBlock && ((TextBlock)element).Text != null
            && ((TextBlock)element).Text.Contains("Analog CLEAN")) as TextBlock;
        Check(timer != null && timer.Interval == TimeSpan.FromMilliseconds(200) && !timer.IsEnabled,
            "synthetic playback timer is initially stopped and has bounded cadence");
        if (demo == null || analog == null || surface == null || state == null || timer == null) return;
        demo.FakeClick();
        Check(timer.IsEnabled && surface.IsPersistence && surface.PersistenceFrameCount == 1
            && surface.PersistenceSampleCount == 1025 && Near(surface.PersistenceTime, 10)
            && state.Text.Contains("1/16 retained sweeps") && state.Text.Contains("0 evicted")
            && state.Text.Contains("host 10.0 s"),
            "playback starts one synthetic sweep at the actual supplied host time");
        now = 10.4; timer.FakeTick();
        var h = new NativePersistenceHistory().Append(ChartLabSamples.PersistenceSweep(0), 10)
            .Append(ChartLabSamples.PersistenceSweep(1), 10.4);
        var map = NativePersistenceMap.Build(h, surface.Viewport, 10.4, 1);
        Check(surface.PersistenceFrameCount == 2 && surface.PersistenceSampleCount == 2050
            && surface.PersistenceVisibleCells == map.VisibleCells && Near(surface.PersistenceTime, 10.4),
            "delivered tick appends exactly one sweep at monotonic elapsed time");
        now = 18.4; timer.FakeTick();
        h = h.Append(ChartLabSamples.PersistenceSweep(2), now);
        map = NativePersistenceMap.Build(h, surface.Viewport, now, 1);
        Check(surface.PersistenceFrameCount == 3 && surface.PersistenceVisibleCells == map.VisibleCells
            && Near(surface.PersistenceTime, now),
            "delayed dispatcher ages history by elapsed time without inventing missed sweeps");
        var ctx = Render(surface); Rect plot = PlotRecord(ctx).Rect;
        double x = plot.Left + .5 * plot.Width, y = plot.Top + .5 * plot.Height;
        NativeViewport before = surface.Viewport;
        surface.FakeDown(Down(x, y));
        now = 18.6; timer.FakeTick(); // refresh must not cancel an in-progress gesture
        surface.FakeMove(Move(x + 50, y + 30, System.Windows.Input.MouseButtonState.Pressed));
        surface.FakeUp(Up(x + 50, y + 30));
        Check(surface.Viewport.XMin < before.XMin && surface.Viewport.YMin > before.YMin
            && surface.PersistenceFrameCount == 4 && !surface.IsMouseCaptured,
            "timer update preserves active left pan and snapshots");
        before = surface.Viewport;
        surface.FakeRightDown(RightDown(x, y)); now = 18.8; timer.FakeTick();
        surface.FakeMove(RightMove(x + 80, y - 80)); surface.FakeRightUp(RightUp(x + 80, y - 80));
        Check(surface.Viewport.XSpan < before.XSpan && surface.Viewport.YSpan < before.YSpan
            && surface.PersistenceFrameCount == 5 && !surface.IsMouseCaptured,
            "timer update preserves active right zoom and snapshots");
        before = surface.Viewport; double last = surface.PersistenceTime; int frames = surface.PersistenceFrameCount;
        bool refused = false;
        try { surface.UpdatePersistence(h, last - .1, 1); } catch (ArgumentException) { refused = true; }
        Check(refused && Near(surface.PersistenceTime, last) && surface.PersistenceFrameCount == frames
            && Near(surface.Viewport.XMin, before.XMin), "backwards display update is atomic and refused");
        now = 18.7; bool tickThrew = false;
        try { timer.FakeTick(); } catch (Exception) { tickThrew = true; }
        Check(!tickThrew && !timer.IsEnabled && surface.PersistenceFrameCount == frames && Near(surface.PersistenceTime, last)
            && state.Text.Contains("host clock error; playback stopped"),
            "backwards host clock stops playback visibly without replacing history");
        now = 19; timer.FakeDeliverQueued();
        Check(!timer.IsEnabled && surface.PersistenceFrameCount == frames && Near(surface.PersistenceTime, last),
            "queued stale tick cannot revive a stopped playback");
        now = 20; demo.FakeClick();
        for (int i = 1; i <= 25; i++) { now = 20 + i * .2; timer.FakeTick(); }
        Check(timer.IsEnabled && surface.PersistenceFrameCount == 16 && surface.PersistenceEvicted == 10
            && surface.PersistenceSampleCount == 16 * 1025 && state.Text.Contains("16/16 retained")
            && state.Text.Contains("10 evicted"), "live history stays bounded and reports actual eviction");
        analog.FakeClick();
        timer.FakeDeliverQueued();
        Check(!timer.IsEnabled && !surface.IsPersistence && surface.DisplaySegmentCount == 1024,
            "switching fixture stops timer and ignores a queued stale callback");
        demo.FakeClick(); Check(timer.IsEnabled, "synthetic playback can be restarted after leaving");
        window.FakeClose(); timer.FakeDeliverQueued();
        Check(!timer.IsEnabled && surface.PersistenceFrameCount == 1,
            "closing window stops and detaches timer without a stale update");
        now = double.NaN; var badWindow = new NativeChartLabWindow(() => now);
        var badTimer = DispatcherTimer.LastCreated; var bad = new List<UIElement>(); Collect((UIElement)badWindow.Content, bad);
        FindButton(bad, "Persistence TEST").FakeClick();
        var badState = bad.Find(v => v is TextBlock && ((TextBlock)v).Text != null
            && ((TextBlock)v).Text.Contains("host clock error; playback stopped")) as TextBlock;
        var badSurface = bad.Find(v => v is NativeChartSurface) as NativeChartSurface;
        Check(!badTimer.IsEnabled && badState != null && badSurface.IsPersistence && badSurface.PersistenceFrameCount == 0,
            "invalid initial clock shows an empty stopped demo instead of fabricated time");
        badWindow.FakeClose();
    }
}
