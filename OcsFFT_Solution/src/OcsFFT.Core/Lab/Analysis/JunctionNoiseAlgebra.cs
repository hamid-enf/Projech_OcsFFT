using System;
using System.Collections.Generic;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class JunctionNoiseAlgebra
    {
        internal static double F(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Junction noise arithmetic exceeds finite support.");
            return value;
        }
        internal static double Positive(double value)
        {
            if (F(value) < 0)
                throw new ArgumentException("Negative junction noise variance/density.");
            return value;
        }
        internal static Complex C(Complex value)
        {
            return new Complex(F(value.Real), F(value.Imaginary));
        }
        internal static Complex Receiver(double frequency, double pole)
        {
            return pole == 0 ? Complex.One : C(1 / new Complex(1, frequency / pole));
        }
        internal static JunctionNoisePower Empty()
        {
            return new JunctionNoisePower();
        }
        internal static JunctionNoisePower Power(double a, double b, Complex cross, double difference)
        {
            a = Positive(a);
            b = Positive(b);
            cross = C(cross);
            difference = Positive(difference);
            double scale = Math.Max(Math.Max(a, b), Math.Max(cross.Magnitude, difference));
            double closure = F(a + b - 2 * cross.Real - difference);
            if (scale > 0 && Math.Abs(closure) / scale > 1e-8)
                throw new ArgumentException("Junction noise differential/cross power identity failed.");
            if ((a == 0 || b == 0) && cross != Complex.Zero)
                throw new ArgumentException("Nonzero cross power cannot accompany an exactly zero auto power; numeric underflow unsupported.");
            double? coherence = null;
            if (a > 0 && b > 0)
            {
                double ratio = F(cross.Magnitude / Math.Sqrt(a) / Math.Sqrt(b));
                double value = F(ratio * ratio);
                if (value > 1 + 1e-8)
                    throw new ArgumentException("Cross spectrum violates positive-semidefinite covariance.");
                coherence = Math.Min(1, value);
            }
            return new JunctionNoisePower
            {
                A = a,
                B = b,
                Cross = cross,
                Difference = difference,
                Coherence = coherence,
                CrossPhaseDegrees = cross.Magnitude > 0 ? (double?)(Math.Atan2(cross.Imaginary, cross.Real) * 180 / Math.PI) : null
            };
        }
        internal static JunctionNoisePower Source(JunctionNoiseTransfer row, JunctionNoiseSource source,
            double frequency, JunctionNoiseRequest request, bool charged)
        {
            var a = C((charged ? row.ChargedA : row.MemorylessA) * Receiver(frequency, request.ReceiverAPoleHz));
            var b = C((charged ? row.ChargedB : row.MemorylessB) * Receiver(frequency, request.ReceiverBPoleHz));
            double density = Positive(source.InputDensity);
            return Power(F(a.Magnitude * a.Magnitude * density), F(b.Magnitude * b.Magnitude * density),
                C(a * Complex.Conjugate(b) * density), F((a - b).Magnitude * (a - b).Magnitude * density));
        }
        internal static JunctionNoisePower Sum(IReadOnlyList<JunctionNoisePower> rows)
        {
            double a = 0, b = 0, difference = 0;
            Complex cross = Complex.Zero;
            foreach (var row in rows)
            {
                a = F(a + row.A);
                b = F(b + row.B);
                cross = C(cross + row.Cross);
                difference = F(difference + row.Difference);
            }
            return Power(a, b, cross, difference);
        }
        internal static JunctionNoisePower Total(IReadOnlyList<JunctionNoiseTransfer> rows,
            IReadOnlyList<JunctionNoiseSource> sources, double frequency, JunctionNoiseRequest request, bool charged)
        {
            if (rows.Count != sources.Count)
                throw new ArgumentException("Junction noise transfer/source identity coverage differs.");
            var powers = new List<JunctionNoisePower>();
            for (int i = 0; i < rows.Count; i++)
                powers.Add(Source(rows[i], sources[i], frequency, request, charged));
            return Sum(powers);
        }
        internal static JunctionNoisePower Trapezoid(JunctionNoisePower previousIntegral,
            JunctionNoisePower left, JunctionNoisePower right, double width)
        {
            if (!double.IsFinite(width) || width <= 0)
                throw new ArgumentException("Noise quadrature needs positive distinct linear-Hz width.");
            double half = width / 2;
            return Power(F(previousIntegral.A + (left.A + right.A) * half),
                F(previousIntegral.B + (left.B + right.B) * half),
                C(previousIntegral.Cross + (left.Cross + right.Cross) * half),
                F(previousIntegral.Difference + (left.Difference + right.Difference) * half));
        }
        internal static JunctionNoisePower Integrate(IReadOnlyList<JunctionNoisePoint> points,
            IReadOnlyList<JunctionNoiseSource> sources, JunctionNoiseRequest request, bool charged, int stride, int source = -1)
        {
            if (stride != 1 && stride != 2)
                throw new ArgumentException("Only fine and nested coarse quadrature are supported.");
            var total = Empty();
            JunctionNoisePower previous = null;
            double last = 0;
            for (int i = 0; i < points.Count; i += stride)
            {
                var point = points[i];
                var power = source < 0 ? (charged ? point.Charged : point.Memoryless) :
                    Source(point.Transfers[source], sources[source], point.FrequencyHz, request, charged);
                if (previous != null)
                    total = Trapezoid(total, previous, power, point.FrequencyHz - last);
                previous = power;
                last = point.FrequencyHz;
            }
            return total;
        }
    }
}
