using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One clock, two DAC tables, one closed XY path. No UI or hardware dependency.
    /// Both arrays use the SAME index and the same sample rate. The last sample is
    /// not a duplicate of the first: the DAC wraps naturally to index zero.</summary>
    public static class ParametricXyArt
    {
        public static void Build(int shape, int count, double turns, double rotationDegrees,
            double width, double height, double centerX, double centerY,
            double phaseDegrees, out double[] x, out double[] y)
        {
            if (shape < 0 || shape > 4 || count < 32 || count > 4096
                || !Finite(turns) || turns < 1 || turns > 16
                || Math.Abs(turns - Math.Round(turns)) > 1e-9
                || count < 64 * turns // otherwise petals/corners alias before the DAC
                || !Finite(rotationDegrees) || !Finite(phaseDegrees)
                || !Finite(width) || !Finite(height) || !Finite(centerX) || !Finite(centerY)
                || width <= 0 || height <= 0 || width > 1 || height > 1
                || Math.Abs(centerX) + width > 1 || Math.Abs(centerY) + height > 1)
                throw new ArgumentException("XY: 32..4096 points, 1..16 turns (at least 64 points/turn for shape detail), width/height > 0; both axes must stay within −1..1.");
            x = new double[count];
            y = new double[count];
            double rot = rotationDegrees * Math.PI / 180.0;
            double phase = phaseDegrees * Math.PI / 180.0;
            double cr = Math.Cos(rot), sr = Math.Sin(rot);
            for (int i = 0; i < count; i++)
            {
                double t = 2 * Math.PI * turns * i / count;
                double u, v;
                // Heart and butterfly are Fourier curves; flower and star are
                // polar. All are bounded explicitly, not normalized by the
                // generated extrema (which can make edits jump in amplitude).
                switch (shape)
                {
                    case 0: // classic Fourier heart, x ∈ [−16,16], y ∈ [−17,12]
                        u = Math.Pow(Math.Sin(t), 3);
                        v = (13 * Math.Cos(t) - 5 * Math.Cos(2*t)
                            - 2 * Math.Cos(3*t) - Math.Cos(4*t) + 2.5) / 14.5;
                        break;
                    case 1: // rose, five petals
                        double r = Math.Cos(5*t);
                        u = r * Math.Cos(t); v = r * Math.Sin(t);
                        break;
                    case 2: // actual 10-vertex star, not a nearly circular 5-lobed rose
                        double sector = t * 5.0 / Math.PI;
                        int vertex = (int)Math.Floor(sector);
                        double blend = sector - vertex;
                        double a0 = vertex * Math.PI / 5.0 - Math.PI / 2.0;
                        double a1 = a0 + Math.PI / 5.0;
                        double r0 = (vertex & 1) == 0 ? 1.0 : 0.43;
                        double r1 = (vertex & 1) == 0 ? 0.43 : 1.0;
                        u = (1.0 - blend) * r0 * Math.Cos(a0) + blend * r1 * Math.Cos(a1);
                        v = (1.0 - blend) * r0 * Math.Sin(a0) + blend * r1 * Math.Sin(a1);
                        break;
                    case 3: // periodic butterfly: the traditional sin(t/12)^5
                            // is NOT 2π-periodic, so a circular DAC table
                            // jumps at the seam (and each extra turn changes
                            // its wings). Keep the wing harmonics periodic.
                        double b = Math.Exp(Math.Cos(t)) - 2 * Math.Cos(4*t)
                            - Math.Pow(Math.Sin(3*t), 5);
                        u = Math.Sin(t) * b / 5.0;
                        v = Math.Cos(t) * b / 5.0;
                        break;
                    default: // Lissajous: phase slides Y relative to X
                        u = Math.Sin(3*t);
                        v = Math.Sin(2*t + phase);
                        break;
                }
                // Rotate before anisotropic scaling: width/height are independent
                // channel authoring controls; an XY transform cannot be achieved
                // by tweaking only one of the two waveforms.
                x[i] = centerX + width * (cr*u - sr*v);
                y[i] = centerY + height * (sr*u + cr*v);
                if (!Finite(x[i]) || !Finite(y[i]) || Math.Abs(x[i]) > 1.000001
                    || Math.Abs(y[i]) > 1.000001)
                    throw new ArgumentException("XY curve exceeds the normalized DAC window; reduce width, height or offset.");
            }
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
