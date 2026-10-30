// Synthetic examples for the experimental Chart Lab only. No hardware input.
using System;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public static class ChartLabSamples
    {
        // Keep deliberate fault fixtures separate from the clean default.
        public static NativeTrace AnalogWithArtifacts() { return BuildAnalog(true); }
        public static NativeTrace AnalogClean() { return BuildAnalog(false); }
        public static NativeTrace DigitalWithGaps() { return BuildDigital(true); }
        public static NativeTrace DigitalClean() { return BuildDigital(false); }

        public static NativeChartDocument AnalogPair()
        {
            const int count = 1025;
            var x = new double[count];
            var y = new double[count];
            for (int i = 0; i < count; i++)
            {
                x[i] = i / 1024.0;
                y[i] = 0.42 * Math.Cos(2.0 * Math.PI * 4.0 * x[i]);
            }
            var series = new[] { new NativeChartSeries("A", AnalogClean()),
                new NativeChartSeries("B", new NativeTrace(x, y, null, NativeTraceMode.Analog)) };
            return new NativeChartDocument(NativeChartLayout.AnalogOverlay, series, -0.8, 0.8);
        }

        // Each step is a real sample time in this deterministic synthetic input;
        // the patterns do not represent a protocol, board port or hardware pin.
        public static NativeChartDocument DigitalLanes(bool includeTestGap)
        {
            const int laneCount = 16, count = 129;
            var lanes = new NativeChartSeries[laneCount];
            for (int lane = 0; lane < laneCount; lane++)
            {
                var x = new double[count];
                var y = new double[count];
                var breaks = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    x[i] = i / 128.0;
                    y[i] = ((i / (2 + lane % 7) + lane) & 1);
                }
                if (includeTestGap && lane == 7)
                {
                    for (int i = 48; i <= 56; i++) y[i] = double.NaN;
                    breaks[96] = true;
                }
                string name = "L" + (lane + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                lanes[lane] = new NativeChartSeries(name, new NativeTrace(x, y, breaks, NativeTraceMode.DigitalStep));
            }
            return new NativeChartDocument(NativeChartLayout.DigitalLanes, lanes, -0.2, 1.2);
        }

        private static NativeTrace BuildAnalog(bool includeTestArtifacts)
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
            if (includeTestArtifacts)
            {
                y[274] = 1.2;                    // intentional, one-sample test peak
                for (int i = 460; i <= 500; i++) y[i] = double.NaN;
                breaks[750] = true;              // intentional discontinuity
            }
            return new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
        }

        private static NativeTrace BuildDigital(bool includeTestArtifacts)
        {
            double[] x = { 0.0, 0.08, 0.14, 0.23, 0.24, 0.30, 0.38, 0.42,
                0.48, 0.56, 0.62, 0.68, 0.73, 0.78, 0.84, 0.90, 1.0 };
            double[] y = { 0, 1, 0, 1, 0, 1, 1, 1,
                0, 1, 0, 1, 0, 1, 1, 0, 0 };
            var breaks = new bool[x.Length];
            if (includeTestArtifacts)
            {
                y[7] = double.NaN;               // intentional missing interval
                breaks[13] = true;               // no invented connection at the seam
            }
            return new NativeTrace(x, y, breaks, NativeTraceMode.DigitalStep);
        }
    }
}
