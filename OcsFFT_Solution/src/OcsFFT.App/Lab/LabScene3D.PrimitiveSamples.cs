using System;
using System.Collections.Generic;
using System.Windows.Media;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private static readonly Int32Collection BoxTriangleIndices = FrozenBoxTriangleIndices();
        private static Int32Collection FrozenBoxTriangleIndices()
        {
            var indices = new Int32Collection(new[]
            {
                0,2,1, 0,3,2, 4,5,6, 4,6,7,
                0,1,5, 0,5,4, 3,7,6, 3,6,2,
                0,4,7, 0,7,3, 1,2,6, 1,6,5
            });
            indices.Freeze();
            return indices;
        }
        private static readonly Int32Collection InstrumentShellTriangleIndices = FrozenInstrumentShellIndices();
        private static Int32Collection FrozenInstrumentShellIndices()
        {
            var indices = new Int32Collection(84);
            for (int i = 1; i < 7; i++)
            {
                indices.Add(0); indices.Add(i + 1); indices.Add(i);
                indices.Add(8); indices.Add(8 + i); indices.Add(8 + i + 1);
            }
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                indices.Add(i); indices.Add(j); indices.Add(8 + j);
                indices.Add(i); indices.Add(8 + j); indices.Add(8 + i);
            }
            indices.Freeze();
            return indices;
        }
        private sealed class SphereAngleSamples
        {
            internal readonly double[] SinPhi, CosPhi, SinTheta, CosTheta;
            internal SphereAngleSamples(int rings)
            {
                int rows = Math.Max(0, checked(rings + 1));
                int columns = Math.Max(0, checked(rings * 2));
                SinPhi = new double[rows]; CosPhi = new double[rows];
                SinTheta = new double[columns]; CosTheta = new double[columns];
                for (int i = 0; i < rows; i++)
                {
                    double phi = Math.PI * i / rings;
                    SinPhi[i] = Math.Sin(phi); CosPhi[i] = Math.Cos(phi);
                }
                for (int j = 0; j < columns; j++)
                {
                    // Preserve the sphere's original angle expression. Reusing
                    // the tube's 2*pi*j/(2*rings) changes rounding of some angles.
                    double theta = Math.PI * j / rings;
                    SinTheta[j] = Math.Sin(theta); CosTheta[j] = Math.Cos(theta);
                }
            }
        }
        private static readonly object SphereAngleLock = new object();
        private static readonly Dictionary<int, SphereAngleSamples> SphereAngleCache = new Dictionary<int, SphereAngleSamples>();
        private static SphereAngleSamples SphereAngles(int rings)
        {
            if (rings < 1 || rings > 64)
                return new SphereAngleSamples(rings);
            lock (SphereAngleLock)
            {
                SphereAngleSamples samples;
                if (!SphereAngleCache.TryGetValue(rings, out samples))
                {
                    samples = new SphereAngleSamples(rings);
                    SphereAngleCache.Add(rings, samples);
                }
                return samples;
            }
        }
    }
}
