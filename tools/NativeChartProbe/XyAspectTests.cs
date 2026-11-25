// Pure letterbox and equal-DIP-per-unit layout tests.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void XyAspectTests()
    {
        NativeXyLayout layout;
        Check(NativeXyAspect.TryFit(View(0, 2, 0, 2), 800, 400, out layout)
            && Near(layout.Left, 200) && Near(layout.Top, 0) && Near(layout.Width, 400) && Near(layout.Height, 400),
            "equal XY scale centers a square in a wide area");
        Check(NativeXyAspect.TryFit(View(0, 4, 0, 2), 400, 400, out layout)
            && Near(layout.Left, 0) && Near(layout.Top, 100) && Near(layout.Width, 400) && Near(layout.Height, 200),
            "equal XY scale letterboxes the short Y span vertically");
        Check(NativeXyAspect.TryFit(View(0, 2, 0, 4), 400, 400, out layout)
            && Near(layout.Left, 100) && Near(layout.Top, 0) && Near(layout.Width, 200) && Near(layout.Height, 400),
            "equal XY scale letterboxes the short X span horizontally");
        Check(NativeXyAspect.TryFit(View(0, 1, 0, 1), 8, 8, out layout)
            && !NativeXyAspect.TryFit(View(0, 1, 0, 1), 7, 8, out layout)
            && !NativeXyAspect.TryFit(View(0, 1e-9, 0, 1e9), 1000, 600, out layout),
            "letterbox accepts the minimum and refuses an unusably thin plot");
        Check(!NativeXyAspect.TryFit(default(NativeViewport), 100, 100, out layout)
            && !NativeXyAspect.TryFit(View(0, 1, 0, 1), double.NaN, 100, out layout)
            && !NativeXyAspect.TryFit(View(0, 1, 0, 1), 100, double.PositiveInfinity, out layout)
            && !NativeXyAspect.TryFit(View(0, 1, 0, 1), 1e10, 100, out layout),
            "letterbox rejects invalid views and non-finite or excessive sizes");
        var rng = new Random(34101); int mismatch = 0, accepted = 0, refused = 0;
        for (int i = 0; i < 20000; i++)
        {
            double xs = Math.Pow(10, -8 + 16 * rng.NextDouble());
            double ys = Math.Pow(10, -8 + 16 * rng.NextDouble());
            double width = 80 + 1120 * rng.NextDouble(), height = 80 + 920 * rng.NextDouble();
            var view = View(0, xs, 0, ys);
            // Independent branch formulation of the maximal centered inner rectangle.
            double ew, eh;
            if (width * ys <= height * xs) { ew = width; eh = width * ys / xs; }
            else { eh = height; ew = height * xs / ys; }
            bool expected = ew >= 8 && eh >= 8;
            bool actual = NativeXyAspect.TryFit(view, width, height, out layout);
            if (actual) accepted++; else refused++;
            if (actual != expected) { mismatch++; continue; }
            if (actual && (Math.Abs(layout.Width - ew) > 1e-10 * width || Math.Abs(layout.Height - eh) > 1e-10 * height
                || Math.Abs(2 * layout.Left + layout.Width - width) > 1e-10 * width
                || Math.Abs(2 * layout.Top + layout.Height - height) > 1e-10 * height)) mismatch++;
        }
        Check(mismatch == 0 && accepted > 100 && refused > 100, "20000 independent XY letterbox layouts");
        Console.WriteLine("XY aspect oracle: 20000 layouts, " + accepted + " accepted / " + refused + " refused, " + mismatch + " mismatches.");
    }
}
