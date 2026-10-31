// Actual UART-preview Lab controls, exercised with fake WPF.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void EncoderPreviewUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(element => element is NativeChartSurface) as NativeChartSurface;
        var normal = FindButton(all, "UART ENC TEST"); var parity = FindButton(all, "UART parity TEST");
        Check(chart != null && normal != null && parity != null, "computed UART preview controls are reachable");
        if (chart == null || normal == null || parity == null) return;
        chart.FakeResize(1200, 480); normal.FakeClick(); var ctx = Render(chart);
        Check(chart.Layout == NativeChartLayout.DigitalLanes && chart.SeriesCount == 1 && chart.ProtocolGuideCount == 23
            && chart.ProtocolSuppressed == 0 && ctx.Texts.Contains("CMD G1") && ctx.Texts.Contains("B0 0x45 'E'")
            && ctx.Texts.Contains("B1 0xA5") && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "one UART preview displays original command and byte labels with explicit guides");
        var command = ctx.TextRecords.Find(t => t.Text == "CMD G1"); var cycle = ctx.TextRecords.Find(t => t.Text == "B0 0x45 'E'");
        Check(command != null && cycle != null && cycle.Point.Y >= command.Point.Y + command.Height,
            "command and cycle labels use separate vertical tracks");
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("UART ENC TEST") && ((TextBlock)element).Text.Contains("8N1")
            && ((TextBlock)element).Text.Contains("no device output"))
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("not hardware output") && ((TextBlock)element).Text.Contains("bit group is unspecified")),
            "preview source, UART settings and unspecified bit group are explicit");
        var cycleFirst = FindButton(all, "Cycle first"); var cyclePrev = FindButton(all, "Cycle prev");
        var cycleNext = FindButton(all, "Cycle next");
        var cycleState = all.Find(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("ENC cycle:")) as TextBlock;
        Check(cycleFirst != null && cyclePrev != null && cycleNext != null && cycleState != null
            && cycleFirst.IsEnabled && !cyclePrev.IsEnabled && cycleNext.IsEnabled,
            "known encoder cycle navigation is available on the UART snapshot");
        if (cycleFirst == null || cyclePrev == null || cycleNext == null || cycleState == null) return;
        var plan = ChartLabProtocol.UartFixture(false); double rate = plan.Clock.Fout;
        var full = chart.Viewport; int count = chart.ProtocolGuideCount;
        cycleFirst.FakeClick(); var view = chart.Viewport;
        Check(cycleState.Text.Contains("1/2") && cycleState.Text.Contains("B0 0x45 'E'")
            && cycleState.Text.Contains("lane 1: display convention")
            && view.XMin <= plan.CycleSpans[0].StartTick / rate && view.XMax >= plan.CycleSpans[0].EndTick / rate
            && view.XSpan < full.XSpan && !cyclePrev.IsEnabled && cycleNext.IsEnabled && chart.ProtocolGuideCount == count,
            "first cycle focuses its exact supplied UART byte span without changing metadata");
        cycleNext.FakeClick(); view = chart.Viewport;
        Check(cycleState.Text.Contains("2/2") && cycleState.Text.Contains("B1 0xA5")
            && view.XMin <= plan.CycleSpans[1].StartTick / rate && view.XMax >= plan.CycleSpans[1].EndTick / rate
            && cyclePrev.IsEnabled && !cycleNext.IsEnabled,
            "next focuses the second exact UART byte and stops at the end");
        var lastView = chart.Viewport;
        Check(!chart.FocusProtocolCycle(1) && chart.Viewport.XMin == lastView.XMin
            && chart.Viewport.XMax == lastView.XMax && cycleState.Text.Contains("2/2"),
            "next at the last cycle refuses without wrapping or moving the view");
        cycleFirst.FakeClick();
        Check(cycleState.Text.Contains("1/2"), "first jumps from the second cycle back to the first");
        cycleNext.FakeClick();
        cyclePrev.FakeClick();
        Check(cycleState.Text.Contains("1/2") && cycleNext.IsEnabled,
            "previous returns to the first cycle without wrapping");
        chart.SetVisibleMask(0);
        Check(!cycleFirst.IsEnabled && !cyclePrev.IsEnabled && !cycleNext.IsEnabled
            && cycleState.Text.Contains("no visible known"), "hidden lanes cannot be navigated as visible cycles");
        chart.SetVisibleMask(1);
        var cycleBands = FindButton(all, "Protocol bands: ON");
        if (cycleBands != null) cycleBands.FakeClick();
        Check(cycleBands != null && !cycleFirst.IsEnabled && cycleState.Text.Contains("no visible known"),
            "hidden band filter disables cycle focus without changing the trace");
        if (cycleBands == null) return;
        cycleBands.FakeClick();
        Check(cycleFirst.IsEnabled && cycleState.Text.Contains("1/2"),
            "restoring the band filter retains the last explicit focus identity");
        var filter = FindButton(all, "Protocol: ALL");
        Check(filter != null && filter.IsEnabled, "protocol source filter remains available");
        if (filter != null)
        {
            filter.FakeClick(); filter.FakeClick();
            Check(!cycleFirst.IsEnabled && cycleState.Text.Contains("no visible known"),
                "decoder-only filter never focuses hidden encoder cycles");
            filter.FakeClick(); filter.FakeClick();
        }
        parity.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolGuideCount == 25 && ctx.Texts.Contains("P=1") && ctx.Texts.Contains("P=0")
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("8E1")), "parity option recompiles and displays both parity bit values");
        FindButton(all, "Analog clean").FakeClick();
        Check(chart.ProtocolGuideCount == 0 && chart.ProtocolMask == 0, "switching away clears encoder preview metadata");
        Check(!cycleFirst.IsEnabled && !cyclePrev.IsEnabled && !cycleNext.IsEnabled
            && cycleState.Text.Contains("no visible known"), "cycle navigation clears on a different snapshot");
        var i2c = FindButton(all, "I2C ENC TEST");
        Check(i2c != null, "synthetic product I2C preview has a separate Lab control");
        if (i2c == null) return;
        i2c.FakeClick(); ctx = Render(chart);
        Check(chart.Layout == NativeChartLayout.DigitalLanes && chart.SeriesCount == 2
            && chart.ProtocolGuideCount > 0 && chart.ProtocolSuppressed == 0
            && ctx.Texts.Contains("I2C SCL") && ctx.Texts.Contains("I2C SDA")
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
                && ((TextBlock)element).Text.Contains("I2C ENC TEST") && ((TextBlock)element).Text.Contains("no device output"))
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
                && ((TextBlock)element).Text.Contains("not a peripheral acknowledgement")),
            "I2C SCL/SDA render as separate simulated roles with honest synthetic ACK provenance");
        Check(all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("command/cycle lane is a display convention")),
            "I2C encoder UI discloses that command and cycle lanes are an adapter convention");
        cycleFirst.FakeClick();
        Check(cycleState.Text.Contains("1/") && cycleState.Text.Contains("START") && cycleNext.IsEnabled
            && cycleState.Text.Contains("lane 2: display convention"),
            "I2C first-cycle navigation follows the explicit START time on the convention-assigned SDA lane");

    }
}
