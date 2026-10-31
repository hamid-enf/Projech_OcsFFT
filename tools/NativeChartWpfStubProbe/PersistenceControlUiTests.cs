// HOLD/decay/clear against the real handlers with a controlled fake clock.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void PersistenceControlUiTests()
    {
        double now = 0;
        var window = new NativeChartLabWindow(() => now);
        var timer = DispatcherTimer.LastCreated; var all = new List<UIElement>(); Collect((UIElement)window.Content, all);
        Button demo = FindButton(all, "Persistence TEST"), analog = FindButton(all, "Analog clean");
        Button input = FindButton(all, "Sweeps: STOPPED"), decay = FindButton(all, "Decay: 1.0s");
        Button clear = FindButton(all, "Clear persistence");
        var surface = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var state = all.Find(e => e is TextBlock && ((TextBlock)e).Text != null
            && ((TextBlock)e).Text.Contains("Analog CLEAN")) as TextBlock;
        var panel = all.Find(e => e is WrapPanel && ((WrapPanel)e).Children.Contains(input)) as WrapPanel;
        Check(demo != null && input != null && decay != null && clear != null && panel != null
            && panel.Visibility == Visibility.Collapsed && !input.IsEnabled,
            "persistence controls are hidden and inactive outside the synthetic demo");
        if (demo == null || analog == null || input == null || decay == null || clear == null || panel == null || surface == null || state == null) return;
        demo.FakeClick();
        Check(timer.IsEnabled && panel.Visibility == Visibility.Visible && input.IsEnabled
            && input.Content.ToString() == "Sweeps: RUN" && decay.Content.ToString() == "Decay: 1.0s",
            "entering persistence exposes RUN and the one-second half-life immediately");
        now = .2; timer.FakeTick(); now = .4; timer.FakeTick();
        var h = new NativePersistenceHistory().Append(ChartLabSamples.PersistenceSweep(0), 0)
            .Append(ChartLabSamples.PersistenceSweep(1), .2).Append(ChartLabSamples.PersistenceSweep(2), .4);
        NativeViewport view = surface.Viewport;
        int count = surface.PersistenceFrameCount; input.FakeClick();
        Check(input.Content.ToString() == "Sweeps: HOLD" && timer.IsEnabled && count == 3,
            "HOLD stops adding sweeps while the host timer remains enabled");
        now = 20.4; timer.FakeTick();
        var expected = NativePersistenceMap.Build(h, view, now, 1);
        Check(surface.PersistenceFrameCount == count && surface.PersistenceVisibleCells == 0
            && surface.PersistenceVisibleCells == expected.VisibleCells && surface.PersistenceGapColumns == expected.GapColumns
            && surface.PersistenceGapColumns > 0 && Near(surface.PersistenceTime, now),
            "held input still fades by elapsed host time and keeps conservative gap bands");
        decay.FakeClick(); expected = NativePersistenceMap.Build(h, view, now, 3);
        Check(decay.Content.ToString() == "Decay: 3.0s" && surface.PersistenceFrameCount == count
            && surface.PersistenceVisibleCells == expected.VisibleCells && Near(surface.Viewport.XMin, view.XMin),
            "long half-life reweights retained snapshots at the same host time without moving view");
        decay.FakeClick(); expected = NativePersistenceMap.Build(h, view, now, double.PositiveInfinity);
        int noFadeCells = expected.VisibleCells;
        Check(decay.Content.ToString() == "Decay: NO FADE" && noFadeCells > 0
            && surface.PersistenceVisibleCells == noFadeCells && surface.PersistenceFrameCount == count,
            "NO FADE restores still-retained display hits, not evicted sweeps");
        now = 200; timer.FakeTick();
        Check(surface.PersistenceFrameCount == count && surface.PersistenceVisibleCells == noFadeCells
            && Near(surface.PersistenceTime, 200) && state.Text.Contains("0 evicted"),
            "NO FADE holds retained hits over a long idle period without adding data");
        clear.FakeClick(); var ctx = Render(surface);
        Check(surface.PersistenceFrameCount == 0 && surface.PersistenceSampleCount == 0
            && surface.PersistenceEvicted == 0 && surface.PersistenceVisibleCells == 0
            && surface.PersistenceGapColumns == 0 && ctx.RectangleRecords.Count == 2
            && input.Content.ToString() == "Sweeps: HOLD" && state.Text.Contains("0 samples total"),
            "clear removes only display history, masks and eviction count, retaining HOLD");
        now = 201; timer.FakeTick();
        Check(surface.PersistenceFrameCount == 0 && surface.PersistenceVisibleCells == 0,
            "empty held persistence stays empty as time advances");
        input.FakeClick(); now = 201.2; timer.FakeTick();
        Check(input.Content.ToString() == "Sweeps: RUN" && surface.PersistenceFrameCount == 1
            && surface.PersistenceSampleCount == 1025, "RUN resumes one synthetic sweep per delivered tick");
        input.FakeClick(); demo.FakeClick();
        Check(input.Content.ToString() == "Sweeps: RUN" && decay.Content.ToString() == "Decay: 1.0s"
            && surface.PersistenceFrameCount == 1 && timer.IsEnabled, "restarting demo resets run and decay controls");
        double previous = surface.PersistenceTime; now = previous - 1; decay.FakeClick();
        Check(!timer.IsEnabled && !input.IsEnabled && !decay.IsEnabled && !clear.IsEnabled
            && Near(surface.PersistenceTime, previous) && state.Text.Contains("host clock error; playback stopped"),
            "invalid clock during a control action stops safely without reweighting history");
        now = previous + 1; analog.FakeClick();
        Check(panel.Visibility == Visibility.Collapsed && !surface.IsPersistence && !timer.IsEnabled,
            "leaving persistence hides controls and stops the timer");
        window.FakeClose();
    }
}
