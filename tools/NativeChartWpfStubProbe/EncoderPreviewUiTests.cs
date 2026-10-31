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
        var filter = FindButton(all, "Protocol: ALL");
        Check(filter != null && filter.IsEnabled, "protocol source filter remains available");
        parity.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolGuideCount == 25 && ctx.Texts.Contains("P=1") && ctx.Texts.Contains("P=0")
            && all.Exists(element => element is TextBlock && !string.IsNullOrEmpty(((TextBlock)element).Text)
            && ((TextBlock)element).Text.Contains("8E1")), "parity option recompiles and displays both parity bit values");
        FindButton(all, "Analog clean").FakeClick();
        Check(chart.ProtocolGuideCount == 0 && chart.ProtocolMask == 0, "switching away clears encoder preview metadata");
    }
}
