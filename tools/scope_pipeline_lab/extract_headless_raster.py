#!/usr/bin/env python3
"""Create a Linux-only harness from the real WPF chart's pure CPU raster methods.

This does not instantiate WPF, exercise a bitmap upload or simulate a monitor.
It deliberately extracts the methods at run time instead of maintaining a copy.
"""
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[2]
source = (root / 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs').read_text(encoding='utf-8-sig')
a = source.index('        private static bool ClipEdge(')
b = source.index('        private RectangleGeometry GetPlotClip(', a)
methods = source[a:b]
c = source.index('        private void RasterizeEnvelopeLine(', b)
d = source.index('        private bool RasterizeEnvelopeFromMirror(', c)
methods += source[c:d]
header = '''using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Acquisition;
internal sealed class RasterProbe
{
    double _xMin, _xMax, _yMin, _yMax;
    bool PixelEnvelopeEnabled = true;
    private sealed class LineRenderState
    {
        public int BucketCount;
        public double BucketLeftX, BucketRightX;
        public bool BucketDirectPlanar;
        public double[] BucketX, BucketMin, BucketMax;
        public bool[] BucketHas, BucketGap;
    }
    private bool RasterizeEnvelopeFromMirror(int[] b, int w, int h, int color, int thickness, bool dashed, int line)
    { throw new Exception("mirror fallback is outside this extracted direct-planar test"); }
'''
footer = '''
    public static void Verify(PlanarDisplayFrameBuilder frame, int rate)
    {
        const int width = 769, height = 257;
        var renderer = new RasterProbe { _xMin = 0, _xMax = 768.0 / rate, _yMin = 0, _yMax = 3.3 };
        for (int ch = 0; ch < 3; ch++)
        {
            var pixels = new int[width * height];
            var values = new double[frame.Count];
            Array.Copy(frame.Values[ch], values, frame.Count);
            // A known missing interval must not become a bridged trace.
            for (int i = 300; i <= 460; i++) values[i] = double.NaN;
            renderer.RasterizeUniformLine(pixels, width, height, ch + 1, 1, false, values, 0, 1.0 / rate);
            foreach (int index in new[] { 32, 127, 255, 500, 700 })
            {
                int x = index;
                int y = (int)Math.Round((height - 1) - values[index] * (height - 1) / 3.3);
                if (pixels[y * width + x] != ch + 1) throw new Exception("raster missed expected sample ch="+ch+" i="+index);
            }
            for (int x = 340; x < 420; x++)
                for (int y = 0; y < height; y++)
                    if (pixels[y * width + x] != 0) throw new Exception("raster bridged NaN gap ch="+ch+" x="+x);
            var line = new LineRenderState { BucketCount = frame.Count, BucketDirectPlanar = true,
                BucketLeftX = 0, BucketRightX = 768.0 / rate, BucketX = frame.Times,
                BucketMin = values, BucketMax = values, BucketHas = new bool[frame.Count], BucketGap = new bool[frame.Count] };
            for (int i = 0; i < frame.Count; i++) { line.BucketHas[i] = !double.IsNaN(values[i]); line.BucketGap[i] = !line.BucketHas[i]; }
            Array.Clear(pixels, 0, pixels.Length);
            renderer.RasterizeEnvelopeLine(pixels, width, height, ch + 1, 1, false, line, ch);
            foreach (int index in new[] { 32, 127, 255, 500, 700 })
            {
                int y = (int)Math.Round((height - 1) - values[index] * (height - 1) / 3.3);
                if (pixels[y * width + index] != ch + 1) throw new Exception("direct raster missed sample ch="+ch+" i="+index);
            }
            for (int x = 340; x < 420; x++)
                for (int y = 0; y < height; y++)
                    if (pixels[y * width + x] != 0) throw new Exception("direct raster bridged gap ch="+ch+" x="+x);
        }
        Console.WriteLine("PASS three-channel builder values -> extracted production static and direct-planar CPU rasters, including NaN gap; chart copy/WPF/compositor not exercised");
    }
}
'''
if len(sys.argv) != 2:
    raise SystemExit('usage: extract_headless_raster.py OUTPUT.cs')
Path(sys.argv[1]).write_text(header + methods + footer)
