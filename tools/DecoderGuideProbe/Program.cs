// Links the real DecoderBandPolicy to simple band/color stubs. No WPF or
// SciChart execution is claimed by this probe.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Charting.Views;
using System.Windows.Media;

namespace System.Windows.Media
{
    public struct Color { public int Id; public Color(int id) { Id = id; } }
}
namespace Enf.OcsFFT.Charting.Views
{
    public sealed class DecoderGuideOptions
    {
        public bool WordSpans, BitGrid, BitValues;
        public DecoderGuideOptions(bool words, bool grid, bool values)
        { WordSpans = words; BitGrid = grid; BitValues = values; }
    }
    public sealed class LaneBand
    {
        public readonly int Lane, Track, DecoderInstance;
        public readonly double StartSeconds, EndSeconds;
        public readonly string Label, Source;
        public readonly Color Color;
        public readonly bool IsError, IsBitCell;
        public LaneBand(int lane, double start, double end, string label, Color color,
            bool error = false, int track = 0, string source = null, bool bit = false, int instance = -1)
        {
            Lane = lane; StartSeconds = start; EndSeconds = end; Label = label;
            Color = color; IsError = error; Track = track; Source = source;
            IsBitCell = bit; DecoderInstance = instance;
        }
    }
}
internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string label)
    {
        if (ok) { passed++; Console.WriteLine("PASS " + label); }
        else { failed++; Console.WriteLine("FAIL " + label); }
    }
    private static LaneBand Band(double a, double b, int track, int instance, bool bit, string label)
    { return new LaneBand(0, a, b, label, new Color(instance), false, track, "test", bit, instance); }
    private static List<LaneBand> Lod(IList<LaneBand> bands, IList<DecoderGuideOptions> options,
        double min, double max, double width, IList<double> gaps)
    { return DecoderBandPolicy.BuildLod(bands, options, true, true, true, 16, min, max, width, new Color(99), gaps); }
    private static void Main()
    {
        var options = new[] { new DecoderGuideOptions(false, true, false), new DecoderGuideOptions(true, false, true) };
        LaneBand aWord = Band(0, 1, 0, 0, false, "A");
        LaneBand aBit = Band(0, 1, 1, 0, true, "b0=1");
        LaneBand bWord = Band(0, 1, 2, 1, false, "B");
        LaneBand bBit = Band(0, 1, 3, 1, true, "b0=0");
        Check(!DecoderBandPolicy.ShowBand(aWord, options, true, true, true)
            && DecoderBandPolicy.ShowBand(bWord, options, true, true, true), "word visibility is per instance");
        Check(DecoderBandPolicy.ShowBitGrid(aBit, options, true)
            && !DecoderBandPolicy.ShowBitValue(aBit, options, true)
            && !DecoderBandPolicy.ShowBitGrid(bBit, options, true)
            && DecoderBandPolicy.ShowBitValue(bBit, options, true), "grid and values are independently per instance");
        Check(!DecoderBandPolicy.ShowBand(aBit, options, false, false, true)
            && !DecoderBandPolicy.ShowBand(bWord, options, true, true, false), "chart-wide switches remain effective");
        var visible = Lod(new[] { aWord, aBit, bWord, bBit }, options, 0, 1, 0, null);
        Check(visible.Count == 3 && !visible.Contains(aWord) && visible.Contains(bWord), "hidden tracks are not rendered");
        var mixed = Lod(new[] { Band(0, 1, 0, 0, false, "word"), Band(1, 2, 0, 0, true, "bit") },
            null, 0, 3, 5, null);
        Check(mixed.Count == 2, "word and bit evidence cannot be merged on a shared track");
        var contiguous = new[] { Band(0, 1, 0, 0, true, "0"), Band(1, 2, 0, 0, true, "1"),
            Band(3, 4, 0, 0, true, "0") };
        var merged = Lod(contiguous, null, 0, 5, 5, null);
        Check(merged.Count == 2 && merged[0].Label == "2×" && merged[0].StartSeconds == 0
            && merged[0].EndSeconds == 2 && merged[1].StartSeconds == 3, "LOD merges adjacent cells only, not idle intervals");
        var separated = Lod(contiguous, null, 0, 5, 5, new[] { 1.0 });
        Check(separated.Count == 3, "LOD does not join adjacent retained samples across a recorded gap");
        var crossing = Lod(new[] { Band(0.5, 1.5, 0, 0, false, "uncertain") }, null, 0, 2, 0, new[] { 1.0 });
        Check(crossing.Count == 0 && DecoderBandPolicy.CrossesGap(0.5, 1.5, new[] { 1.0 })
            && !DecoderBandPolicy.CrossesGap(0, 1, new[] { 1.0 }), "cross-gap bands omitted; ending at a gap is allowed");
        Check(Lod(contiguous, null, 3.1, 3.9, 0, null).Count == 1, "viewport excludes off-screen bands");
        var invalid = Lod(new[] { Band(double.NaN, 1, 0, 0, false, "bad"),
            Band(2, 1, 0, 0, false, "bad") }, null, 0, 3, 0, null);
        Check(invalid.Count == 0, "invalid time spans are refused");
        var capped = DecoderBandPolicy.Limit(new List<LaneBand>(contiguous), 2);
        Check(capped.Count == 2 && capped[0] == contiguous[0] && capped[1] == contiguous[1],
            "display budget samples existing bands instead of inventing merged spans");
        Console.WriteLine("RESULT " + passed + " passed / " + failed + " failed");
        if (failed != 0) Environment.ExitCode = 1;
    }
}
