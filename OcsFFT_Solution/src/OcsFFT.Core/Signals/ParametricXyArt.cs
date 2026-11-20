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
            if (shape < 0 || shape > 7 || !Finite(phaseDegrees))
                throw new ArgumentException("Unknown XY shape or non-finite phase.");
            ValidateGeometry(count, turns, rotationDegrees, width, height, centerX, centerY);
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
                    case 4: // Lissajous: phase slides Y relative to X
                        u = Math.Sin(3*t);
                        v = Math.Sin(2*t + phase);
                        break;
                    case 5: // circle: useful XY symmetry / gain calibration
                        u = Math.Cos(t); v = Math.Sin(t);
                        break;
                    case 6: // lemniscate: one smooth figure-eight crossing
                        u = Math.Sin(t); v = Math.Sin(2*t) / 2.0;
                        break;
                    default: // trefoil-like closed knot projection
                        u = (Math.Sin(t) + 2 * Math.Sin(2*t)) / 3.0;
                        v = (Math.Cos(t) - 2 * Math.Cos(2*t)) / 3.0;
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

        /// <summary>Two authored formulas define the complete, synchronized
        /// DAC orbit. p is 0..1 for EACH turn, a=2πp, t=i/previewFs seconds;
        /// n and fs retain the ordinary expression semantics. Formulas are
        /// compiled once, sampled together, and must CLOSE at p=1. No
        /// independent first-return cut or endpoint duplication is applied.</summary>
        public static void BuildCustom(string formulaX, string formulaY,
            int count, int turns, double previewFs, double rotationDegrees,
            double width, double height, double centerX, double centerY,
            out double[] x, out double[] y)
        {
            ValidateGeometry(count, turns, rotationDegrees, width, height, centerX, centerY);
            if (count % turns != 0)
                throw new ArgumentException("Custom XY points must be divisible by turns for exact repeated orbits.");
            if (!Finite(previewFs) || previewFs <= 0)
                throw new ArgumentException("Custom XY preview sample rate must be positive and finite.");
            ExpressionEvaluator.CompiledExpression fx, fy;
            try { fx = ExpressionEvaluator.Compile(formulaX, "p", "a"); }
            catch (FormatException ex) { throw new FormatException("X formula: " + ex.Message, ex); }
            try { fy = ExpressionEvaluator.Compile(formulaY, "p", "a"); }
            catch (FormatException ex) { throw new FormatException("Y formula: " + ex.Message, ex); }
            var vars = new double[2];
            int perTurn = count / turns;
            // Validate the exact mathematical boundary, not the sample just
            // before it: a steep but correctly periodic curve can legitimately
            // have a nonzero last-to-first DAC step.
            for (int turn = 0; turn < turns; turn++)
            {
                int start = turn * perTurn;
                vars[0] = 0; vars[1] = 0;
                double x0 = fx.Evaluate(start / previewFs, start, previewFs, vars);
                double y0 = fy.Evaluate(start / previewFs, start, previewFs, vars);
                vars[0] = 1; vars[1] = 2 * Math.PI;
                double x1 = fx.Evaluate((start + perTurn) / previewFs,
                    start + perTurn, previewFs, vars);
                double y1 = fy.Evaluate((start + perTurn) / previewFs,
                    start + perTurn, previewFs, vars);
                if (!Finite(x0) || !Finite(y0) || !Finite(x1) || !Finite(y1)
                    || Math.Abs(x0 - x1) > 1e-6 || Math.Abs(y0 - y1) > 1e-6)
                    throw new ArgumentException("Custom XY formula does not close at turn "
                        + (turn + 1) + " (p=0 vs p=1). Use periodic expressions in a; no open-seam upload.");
            }
            x = new double[count]; y = new double[count];
            double rot = rotationDegrees * Math.PI / 180.0;
            double cr = Math.Cos(rot), sr = Math.Sin(rot);
            for (int i = 0; i < count; i++)
            {
                double p = (i % perTurn) / (double)perTurn;
                vars[0] = p; vars[1] = 2 * Math.PI * p;
                double u = fx.Evaluate(i / previewFs, i, previewFs, vars);
                double v = fy.Evaluate(i / previewFs, i, previewFs, vars);
                if (!Finite(u) || !Finite(v))
                    throw new ArgumentException("Custom XY formula is non-finite at sample " + i + ".");
                x[i] = centerX + width * (cr * u - sr * v);
                y[i] = centerY + height * (sr * u + cr * v);
                if (!Finite(x[i]) || !Finite(y[i]) || Math.Abs(x[i]) > 1.000001
                    || Math.Abs(y[i]) > 1.000001)
                    throw new ArgumentException("Custom XY exceeds normalized −1..1 at sample " + i
                        + "; reduce width/height or center (no silent clipping).");
            }
        }

        private static void ValidateGeometry(int count, double turns, double rotation,
            double width, double height, double centerX, double centerY)
        {
            if (count < 64 || count > 4096 || !Finite(turns) || turns < 1 || turns > 16
                || Math.Abs(turns - Math.Round(turns)) > 1e-9 || count < 64 * turns
                || !Finite(rotation) || !Finite(width) || !Finite(height)
                || !Finite(centerX) || !Finite(centerY) || width <= 0 || height <= 0
                || width > 1 || height > 1 || Math.Abs(centerX) + width > 1
                || Math.Abs(centerY) + height > 1)
                throw new ArgumentException("XY: 64..4096 points, 1..16 whole turns (at least 64 points/turn); positive widths and both axes within −1..1.");
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
