// Synthetic examples for the experimental Chart Lab only. No hardware input.
using System;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public static class ChartLabSamples
    {
        public static NativeTrace Analog()
        {
            const int count = 1025;
            var x = new double[count];
            var y = new double[count];
            var breaks = new bool[count];
            for (int i = 0; i < count; i++)
            {
                x[i] = i / 1024.0;
                y[i] = 0.65 * Math.Sin(2.0 * Math.PI * 4.0 * x[i]);
            }
            y[274] = 1.2;                    // one-sample peak, not a measurement
            for (int i = 460; i <= 500; i++) y[i] = double.NaN;
            breaks[750] = true;              // explicit discontinuity before this sample
            return new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
        }

        public static NativeTrace Digital()
        {
            double[] x = { 0.0, 0.08, 0.14, 0.23, 0.24, 0.30, 0.38, 0.42,
                0.48, 0.56, 0.62, 0.68, 0.73, 0.78, 0.84, 0.90, 1.0 };
            double[] y = { 0, 1, 0, 1, 0, 1, 1, double.NaN,
                0, 1, 0, 1, 0, 1, 1, 0, 0 };
            var breaks = new bool[x.Length];
            breaks[13] = true;               // no guessed connection across this seam
            return new NativeTrace(x, y, breaks, NativeTraceMode.DigitalStep);
        }
    }
}
