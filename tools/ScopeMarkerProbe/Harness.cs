// The runner inserts actual SimpleLineChart marker methods into this fake
// chart. These stand-ins test ownership, not WPF/SciChart or visual layout.
using System;
using System.Collections.Generic;
using System.Linq;

internal enum AnnotationCoordinateMode { Relative, RelativeY }
internal enum HorizontalAnchorPoint { Center, Right }
internal enum VerticalAnchorPoint { Top }
internal sealed class DoubleCollection : List<double> { }
internal class AnnotationBase { public double X1, Y1; public AnnotationCoordinateMode CoordinateMode; }
internal sealed class VerticalLineAnnotation : AnnotationBase
{ public object Stroke; public int StrokeThickness; public DoubleCollection StrokeDashArray; }
internal sealed class TextAnnotation : AnnotationBase
{
    public string Text; public object Foreground, Background; public int FontSize;
    public HorizontalAnchorPoint HorizontalAnchorPoint; public VerticalAnchorPoint VerticalAnchorPoint;
}
internal sealed class Surface
{
    public readonly List<AnnotationBase> Annotations = new List<AnnotationBase>();
    public double ActualWidth = 800, ActualHeight = 400;
}
internal sealed class ChartHarness
{
    private readonly Surface Chart = new Surface();
    private readonly List<AnnotationBase> _pointMarkerAnnotations = new List<AnnotationBase>();
    private readonly Dictionary<string, List<AnnotationBase>> _namedPointMarkerAnnotations =
        new Dictionary<string, List<AnnotationBase>>(StringComparer.Ordinal);
    private readonly List<AnnotationBase> _regionAnnotations = new List<AnnotationBase>();
    private readonly List<AnnotationBase> _guideAnnotations = new List<AnnotationBase>();
    private static readonly object MarkerLineBrush = new object(), MarkerRegionBrush = new object(),
        MarkerTextBrush = new object(), LabelChipBackground = new object();
    private double ActualWidth = 800, ActualHeight = 400;
    private bool TryGetVisibleXRange(out double min, out double max) { min = 0; max = 100; return true; }
    // INSERT_MARKER_METHODS
    public AnnotationBase[] Named(string owner)
    {
        List<AnnotationBase> group;
        return _namedPointMarkerAnnotations.TryGetValue(owner, out group) ? group.ToArray() : new AnnotationBase[0];
    }
    public bool Contains(AnnotationBase a) { return Chart.Annotations.Contains(a); }
    public int SurfaceCount { get { return Chart.Annotations.Count; } }
    public AnnotationBase AddGuide() { var a = new AnnotationBase(); _guideAnnotations.Add(a); Chart.Annotations.Add(a); return a; }
    public AnnotationBase AddCursor() { var a = new AnnotationBase(); Chart.Annotations.Add(a); return a; }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    public static int Main()
    {
        var c = new ChartHarness();
        c.SetPointMarkers("scope.search", new[] { 1.0, 2.0 }, new[] { "s1", "s2" });
        AnnotationBase[] originalSearch = c.Named("scope.search");
        c.SetPointMarkers("scope.mask-fail", new[] { 3.0 }, new[] { "fail" });
        AnnotationBase[] originalMask = c.Named("scope.mask-fail");
        c.SetRegionMarkers(new[] { 0.0 }, new[] { 5.0 }, new[] { "mask region" });
        AnnotationBase guide = c.AddGuide(), cursor = c.AddCursor();
        Check("search, mask, region, guide and cursor can coexist", originalSearch.Length == 4
            && originalMask.Length == 2 && c.SurfaceCount == 11);
        c.SetPointMarkers("scope.mask-fail", new[] { 4.0, 5.0 }, new[] { "f1", "f2" });
        Check("mask refresh retains the exact search objects without rebuilding them", originalSearch.All(c.Contains)
            && originalSearch.SequenceEqual(c.Named("scope.search")) && originalMask.All(x => !c.Contains(x))
            && c.Contains(guide) && c.Contains(cursor));
        AnnotationBase[] mask = c.Named("scope.mask-fail");
        c.SetPointMarkers("scope.search", new[] { 7.0 }, new[] { "new search" });
        Check("new search preserves mask, region, guide and cursor", mask.All(c.Contains)
            && c.Named("scope.search").Length == 2 && c.Contains(guide) && c.Contains(cursor) && c.SurfaceCount == 11);
        var retained = c.Named("scope.search"); bool rejected = false;
        try { c.SetPointMarkers("scope.search", new[] { 1.0, 2.0 }, new[] { "only one" }); }
        catch (ArgumentException) { rejected = true; }
        Check("invalid replacement does not silently erase the existing owner", rejected && retained.SequenceEqual(c.Named("scope.search")));
        c.ClearPointMarkers("scope.search");
        Check("clearing search leaves mask and unrelated annotation families", c.Named("scope.search").Length == 0
            && mask.All(c.Contains) && c.Contains(guide) && c.Contains(cursor) && c.SurfaceCount == 9);
        c.SetPointMarkers(new[] { 9.0 }, new[] { "legacy" });
        c.ClearPointMarkers();
        Check("legacy point clear does not clear named owners", mask.All(c.Contains) && c.SurfaceCount == 9);
        c.ClearRegionMarkers();
        Check("clearing regions leaves mask, guides and cursors", mask.All(c.Contains)
            && c.Contains(guide) && c.Contains(cursor) && c.SurfaceCount == 6);
        var many = new double[202]; var labels = new string[202];
        for (int i = 0; i < many.Length; i++) { many[i] = i; labels[i] = "S" + i; }
        c.SetPointMarkers("scope.search", many, labels);
        var search = c.Named("scope.search");
        Check("independent search cap reports hidden points without evicting mask points", search.Length == 401
            && search.OfType<TextAnnotation>().Any(x => x.Text == "+2 more markers not shown") && mask.All(c.Contains));
        c.ClearMarkers();
        Check("global clear removes every owned marker group but preserves the cursor", c.SurfaceCount == 1
            && c.Contains(cursor) && c.Named("scope.search").Length == 0 && c.Named("scope.mask-fail").Length == 0);
        bool badOwner = false; try { c.ClearPointMarkers(" "); } catch (ArgumentException) { badOwner = true; }
        Check("blank marker owner is rejected", badOwner);
        Console.WriteLine("SCOPE MARKER OWNERSHIP: " + pass + " passed / " + fail + " failed (fake chart; no WPF/SciChart)");
        return fail == 0 ? 0 : 1;
    }
}
