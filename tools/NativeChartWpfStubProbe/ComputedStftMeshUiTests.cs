// Actual STFT-to-3D controls exercised with fake WPF, not real rendering.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void ComputedStftMeshUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var mesh = all.Find(e => e is NativeMeshSurface) as NativeMeshSurface;
        var synthetic = FindButton(all, "3D heights TEST"); var calc = FindButton(all, "3D STFT CALC");
        var gap = FindButton(all, "3D STFT gap");
        Check(mesh != null && synthetic != null && calc != null && gap != null, "independent 3D STFT controls are reachable below Lab");
        if (mesh == null || synthetic == null || calc == null || gap == null) return;
        mesh.FakeResize(900, 340); int demoSegments = mesh.SegmentCount; calc.FakeClick();
        var ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.SegmentCount == 3087 && ctx.Lines.Count == 3087 + 3 && ctx.ClipDepth == 0 && !ctx.NonFinitePoint,
            "clean computed 3D STFT draws all 33 by 48 adjacent vertices safely");
        Check(ctx.Texts.Contains("-110 dB") && ctx.Texts.Contains("0 dB"),
            "computed 3D STFT spectrum scale is labelled with its actual clipped dB endpoints");
        Check(all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("product STFT of synthetic chirp")
            && ((TextBlock)e).Text.Contains("frame-cell starts 0.000333333–0.0316667 s")
            && ((TextBlock)e).Text.Contains("bin centres 0–24000 Hz")
            && ((TextBlock)e).Text.Contains("dB clipped to -110..0")
            && ((TextBlock)e).Text.Contains("independent of 2D selection")
            && ((TextBlock)e).Text.Contains("Not board data, calibrated voltage, or a measurement")),
            "3D source, physical endpoint units, display clipping and limits are stated");
        FindButton(all, "3D rotate +").FakeClick();
        Check(mesh.SegmentCount == 3087 && mesh.YawDegrees != NativeMeshView.Initial.Yaw, "3D rotation retains computed mesh");
        gap.FakeClick(); ctx = new DrawingContext(); mesh.FakeRender(ctx);
        Check(mesh.SegmentCount == 2924 && ctx.Lines.Count == 2924 + 3 && !ctx.NonFinitePoint && ctx.ClipDepth == 0
            && mesh.YawDegrees == NativeMeshView.Initial.Yaw
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("intentional invalid sample") && ((TextBlock)e).Text.Contains("66 UNKNOWN vertices")),
            "gap calculation resets the view, omits missing-frame edges and discloses unknown count");
        calc.FakeClick();
        Check(mesh.SegmentCount == 3087 && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("0 UNKNOWN vertices")), "clean 3D calculation restores missing columns");
        synthetic.FakeClick();
        Check(mesh.SegmentCount == demoSegments && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("not STFT, board data, or a measurement")),
            "original independent synthetic-height demo and its provenance are restored");
    }
}
