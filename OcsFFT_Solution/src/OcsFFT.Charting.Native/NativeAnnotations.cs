// ENF Chart Lab — bounded display annotations, never an event/measurement engine.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public enum NativeAnnotationKind { TimeMarker, TimeRegion, HorizontalGuide }

    /// <summary>One caller-supplied coordinate or interval. It does not infer
    /// a trigger, bit boundary, edge, decode result or measurement.</summary>
    public sealed class NativeAnnotation
    {
        private NativeAnnotation(NativeAnnotationKind kind, double start, double end, string label)
        { Kind = kind; Start = start; End = end; Label = label; }
        public NativeAnnotationKind Kind { get; private set; }
        public double Start { get; private set; }
        public double End { get; private set; }
        public string Label { get; private set; }
        public static NativeAnnotation Marker(double time, string label)
        { return Create(NativeAnnotationKind.TimeMarker, time, time, label); }
        public static NativeAnnotation Region(double start, double end, string label)
        { return Create(NativeAnnotationKind.TimeRegion, start, end, label); }
        public static NativeAnnotation Guide(double value, string label)
        { return Create(NativeAnnotationKind.HorizontalGuide, value, value, label); }
        private static NativeAnnotation Create(NativeAnnotationKind kind, double start, double end, string label)
        {
            if (!NativeTrace.IsBounded(start) || !NativeTrace.IsBounded(end)
                || (kind == NativeAnnotationKind.TimeRegion && end <= start))
                throw new ArgumentException("Annotation coordinates must be finite and ordered.");
            if (string.IsNullOrWhiteSpace(label) || label.Length > 24 || label != label.Trim())
                throw new ArgumentException("Annotation label must be 1..24 trimmed characters.", "label");
            foreach (char c in label)
                if (char.IsControl(c)) throw new ArgumentException("Annotation label contains a control character.", "label");
            return new NativeAnnotation(kind, start, end, label);
        }
    }

    /// <summary>Copy of a bounded annotation array; annotations are immutable.
    /// Separate from cursors and from the data snapshot.</summary>
    public sealed class NativeAnnotationSet
    {
        public const int MaxAnnotations = 32;
        private readonly NativeAnnotation[] _items;
        public NativeAnnotationSet(NativeAnnotation[] items)
        {
            if (items == null) throw new ArgumentNullException("items");
            if (items.Length > MaxAnnotations) throw new ArgumentException("Too many annotations.", "items");
            var copy = (NativeAnnotation[])items.Clone();
            foreach (NativeAnnotation item in copy)
                if (item == null) throw new ArgumentException("An annotation is null.", "items");
            _items = copy;
        }
        public int Count { get { return _items.Length; } }
        public NativeAnnotation At(int i) { return _items[i]; }
    }

    public struct NativeAnnotationProjection
    {
        public double Start { get; private set; }
        public double End { get; private set; }
        public static bool TryCreate(NativeAnnotation annotation, NativeViewport view, out NativeAnnotationProjection result)
        {
            result = default(NativeAnnotationProjection);
            if (annotation == null || !view.IsValid) return false;
            if (annotation.Kind == NativeAnnotationKind.HorizontalGuide)
            {
                if (annotation.Start < view.YMin || annotation.Start > view.YMax) return false;
                double y = (annotation.Start - view.YMin) / view.YSpan;
                result = new NativeAnnotationProjection { Start = Unit(y), End = Unit(y) };
                return true;
            }
            if (annotation.Kind == NativeAnnotationKind.TimeMarker)
            {
                if (annotation.Start < view.XMin || annotation.Start > view.XMax) return false;
                double x = (annotation.Start - view.XMin) / view.XSpan;
                result = new NativeAnnotationProjection { Start = Unit(x), End = Unit(x) };
                return true;
            }
            if (annotation.End <= view.XMin || annotation.Start >= view.XMax) return false;
            double start = Math.Max(view.XMin, annotation.Start), end = Math.Min(view.XMax, annotation.End);
            result = new NativeAnnotationProjection { Start = Unit((start - view.XMin) / view.XSpan),
                End = Unit((end - view.XMin) / view.XSpan) };
            return result.End > result.Start;
        }
        private static double Unit(double value) { return Math.Max(0.0, Math.Min(1.0, value)); }
    }
}
