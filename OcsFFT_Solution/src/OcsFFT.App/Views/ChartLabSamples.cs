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

        /// <summary>Explicit synthetic dB-shaped bins, not FFT output.</summary>
        public static NativeTrace SpectrumDemo()
        {
            const int count = 241;
            var hz = new double[count]; var db = new double[count];
            for (int i = 0; i < count; i++)
            {
                hz[i] = i * 100.0;
                double a = (hz[i] - 1200.0) / 260.0;
                double b = (hz[i] - 4800.0) / 520.0;
                double c = (hz[i] - 11200.0) / 900.0;
                db[i] = -102.0 + 76.0 * Math.Exp(-a * a)
                    + 49.0 * Math.Exp(-b * b) + 31.0 * Math.Exp(-c * c);
            }
            return new NativeTrace(hz, db, null, NativeTraceMode.Analog);
        }

        /// <summary>Two synthetic step lanes with an explicit shared gap.</summary>
        public static NativeChartDocument ProtocolDemo()
        {
            double[] time = { 0, .08, .17, .25, .38, .46, .54, .64, .76, .88, 1 };
            double[] enc = { 0, 1, 0, 1, 0, double.NaN, 0, 1, 1, 0, 0 };
            double[] dec = { 0, 0, 1, 0, 0, double.NaN, 0, 1, 1, 0, 0 };
            return new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
                new NativeChartSeries("ENC", new NativeTrace(time, enc, null, NativeTraceMode.DigitalStep)),
                new NativeChartSeries("DEC", new NativeTrace(time, dec, null, NativeTraceMode.DigitalStep)) }, -0.2, 1.2);
        }

        /// <summary>All frame, bit and marker times below are supplied
        /// explicitly. These are not product encoder/decoder results.</summary>
        public static NativeProtocolGuides ProtocolDemoGuides(NativeChartDocument document)
        {
            var e = NativeProtocolSource.Encoder; var d = NativeProtocolSource.Decoder;
            var frame = NativeProtocolShape.Frame; var bit = NativeProtocolShape.Bit; var marker = NativeProtocolShape.Marker;
            return new NativeProtocolGuides(document, new[] {
                new NativeProtocolGuide(e, frame, 0, .08, .38, "ENC G1 0x5", 1),
                new NativeProtocolGuide(e, bit, 0, .08, .17, "G1 b0=1", 1),
                new NativeProtocolGuide(e, bit, 0, .17, .25, "G1 b1=0", 1),
                new NativeProtocolGuide(e, bit, 0, .25, .38, "G1 b2=1", 1),
                new NativeProtocolGuide(e, marker, 0, .17, .17, "G1 mark", 1),
                new NativeProtocolGuide(e, frame, 0, .35, .60, "ENC unknown", 99),
                new NativeProtocolGuide(d, frame, 1, .54, .88, "DEC G2 0x3", 2),
                new NativeProtocolGuide(d, bit, 1, .54, .64, "G2 b0=0", 2),
                new NativeProtocolGuide(d, bit, 1, .64, .76, "G2 b1=1", 2),
                new NativeProtocolGuide(d, bit, 1, .76, .88, "G2 b2=1", 2),
                new NativeProtocolGuide(d, marker, 1, .76, .76, "G2 mark", 2),
                new NativeProtocolGuide(d, frame, 1, .40, .64, "DEC unknown", 98) });
        }

        /// <summary>Explicit synthetic time-frequency cells; not STFT output.</summary>
        public static NativeHeatmap HeatmapDemo()
        {
            const int columns = 48, rows = 32;
            var times = new double[columns + 1]; var frequencies = new double[rows + 1];
            var levels = new double[rows, columns];
            for (int c = 0; c <= columns; c++) times[c] = c / 48.0;
            for (int r = 0; r <= rows; r++) frequencies[r] = r * 750.0;
            for (int r = 0; r < rows; r++) for (int c = 0; c < columns; c++)
            {
                double frequency = (frequencies[r] + frequencies[r + 1]) * 0.5;
                double ridge = 2400.0 + 14500.0 * c / (columns - 1.0);
                double distance = (frequency - ridge) / 1500.0;
                levels[r, c] = -104.0 + 76.0 * Math.Exp(-distance * distance)
                    + 4.0 * Math.Sin(c * 0.3 + r * 0.6);
                if (c == 21 || c == 22) levels[r, c] = double.NaN;
            }
            return new NativeHeatmap(times, frequencies, levels);
        }

        /// <summary>Independent 3D fixture with an explicit missing patch.</summary>
        public static NativeHeightMesh MeshDemo()
        {
            const int rows = 29, columns = 37;
            var heights = new double[rows, columns];
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < columns; col++)
                {
                    double x = 2.0 * col / (columns - 1) - 1.0;
                    double y = 2.0 * row / (rows - 1) - 1.0;
                    heights[row, col] = 0.54 * Math.Exp(-3.5 * (x * x + y * y))
                        + 0.18 * Math.Sin(8.0 * x) * Math.Cos(7.0 * y);
                }
            for (int row = 10; row <= 12; row++)
                for (int col = 18; col <= 20; col++) heights[row, col] = double.NaN;
            return new NativeHeightMesh(heights);
        }

        public static NativeTrace DigitalWithGaps() { return BuildDigital(true); }
        public static NativeTrace DigitalClean() { return BuildDigital(false); }

        // Lab-only normalized table. Missing entries and a discontinuity are
        // deliberate: selection and later authoring must not invent data.
        public static NativeTrace EditorTable()
        {
            const int count = 257;
            var x = new double[count]; var y = new double[count]; var breaks = new bool[count];
            for (int i = 0; i < count; i++)
            {
                x[i] = i / 256.0;
                y[i] = 0.62 * Math.Sin(2.0 * Math.PI * 3.0 * x[i]);
            }
            for (int i = 114; i <= 124; i++) y[i] = double.NaN;
            breaks[188] = true;
            return new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
        }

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

        // Synthetic index-paired XY input; neither its units nor its pairing
        // represent hardware calibration or synchronized acquisition.
        public static NativeXyTrace XyWithGaps() { return XyWithGaps(0.0); }

        // A fixed set of synthetic phase variants; never an acquired stream.
        public static NativeXyFrameSet XyTrailFrames()
        {
            var frames = new NativeXyTrace[5];
            for (int i = 0; i < frames.Length; i++) frames[i] = XyWithGaps((i - 4) * .10);
            return new NativeXyFrameSet(frames);
        }

        private static NativeXyTrace XyWithGaps(double offset)
        {
            const int count = 1025;
            var x = new double[count]; var y = new double[count]; var breaks = new bool[count];
            for (int i = 0; i < count; i++)
            {
                double phase = 2.0 * Math.PI * i / (count - 1);
                x[i] = Math.Sin(2.0 * phase);
                y[i] = Math.Sin(3.0 * phase + 0.4 + offset);
            }
            for (int i = 250; i <= 300; i++) x[i] = double.NaN;
            breaks[750] = true;
            return new NativeXyTrace(x, y, breaks);
        }

        // Each synthetic sweep has explicit missing samples and a seam. Its
        // presentation timestamp belongs to the lab history, not the X axis.
        public static NativeTrace PersistenceSweep(int phaseIndex)
        {
            if (phaseIndex < 0) throw new ArgumentOutOfRangeException("phaseIndex");
            const int count = 1025;
            var x = new double[count]; var y = new double[count]; var breaks = new bool[count];
            double phase = (phaseIndex % 32) * 0.10;
            for (int i = 0; i < count; i++)
            {
                x[i] = i / 1024.0;
                y[i] = 0.62 * Math.Sin(2.0 * Math.PI * 4.0 * x[i] + phase)
                    + 0.10 * Math.Sin(2.0 * Math.PI * 9.0 * x[i] - phase * 0.5);
            }
            for (int i = 460; i <= 500; i++) y[i] = double.NaN;
            breaks[750] = true;
            return new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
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

        // Deterministic lab-only record. Peaks are single original samples;
        // gaps and seam are deliberate and do not describe board continuity.
        public static NativeDenseAnalog DenseAnalogWithArtifacts()
        {
            const int count = 65536;
            var x = new double[count]; var y = new double[count]; var breaks = new bool[count];
            for (int i = 0; i < count; i++)
            {
                x[i] = i / 65535.0;
                y[i] = 0.45 * Math.Sin(2.0 * Math.PI * 12.0 * x[i]);
            }
            y[20000] = 1.2; y[42000] = -1.15; // intentional one-sample test peaks
            for (int i = 29491; i <= 32112; i++) y[i] = double.NaN;
            breaks[49152] = true;
            return new NativeDenseAnalog(x, y, breaks);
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
