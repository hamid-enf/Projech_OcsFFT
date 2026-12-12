using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private sealed class TubeCircleSamples
        {
            internal readonly double[] Cosines;
            internal readonly double[] Sines;
            internal TubeCircleSamples(int segments)
            {
                int count = Math.Max(0, segments);
                Cosines = new double[count];
                Sines = new double[count];
                for (int index = 0; index < count; index++)
                {
                    double angle = 2.0 * Math.PI * index / segments;
                    Cosines[index] = Math.Cos(angle);
                    Sines[index] = Math.Sin(angle);
                }
            }
        }
        private static readonly object TubeCircleLock = new object();
        private static readonly Dictionary<int, TubeCircleSamples> TubeCircles = new Dictionary<int, TubeCircleSamples>();
        private static TubeCircleSamples TubeCircle(int segments)
        {
            // Bound process-wide retained cache independently of scene size.
            // Unusual resolutions still work but are not retained forever.
            if (segments < 3 || segments > 128)
                return new TubeCircleSamples(segments);
            lock (TubeCircleLock)
            {
                TubeCircleSamples samples;
                if (!TubeCircles.TryGetValue(segments, out samples))
                {
                    samples = new TubeCircleSamples(segments);
                    TubeCircles.Add(segments, samples);
                }
                return samples;
            }
        }
    }
}
