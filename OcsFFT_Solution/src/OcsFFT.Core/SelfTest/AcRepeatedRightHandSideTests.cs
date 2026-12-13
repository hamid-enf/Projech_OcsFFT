using System;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcRepeatedRightHandSideTests
    {
        internal static void Run()
        {
            foreach (int n in new[] { 1, 2, 9, 17 })
            {
                var system = new AcSystem { Order = n, Real = new double[n * n], Imaginary = new double[n * n],
                    BReal = new double[n], BImaginary = new double[n] };
                for (int row = 0; row < n; row++)
                    for (int col = 0; col < n; col++)
                    {
                        system.Real[row * n + col] = row == col ? n + 3 : ((row + col) % 5 - 2) * .0625;
                        system.Imaginary[row * n + col] = (row - col) * .03125;
                    }
                AcRepeatedRightHandSides factors = null;
                for (int drive = 0; drive < 5; drive++)
                {
                    for (int row = 0; row < n; row++)
                    {
                        system.BReal[row] = (row + drive) * .125;
                        system.BImaginary[row] = (row - drive) * .0625;
                    }
                    var previous = factors;
                    double[] a, b, expectedA, expectedB;
                    AcRepeatedRightHandSides.Solve(system, ref factors, out a, out b);
                    AcAnalysis.SolveComplex(system, out expectedA, out expectedB);
                    bool same = previous == null || ReferenceEquals(previous, factors);
                    for (int row = 0; row < n; row++)
                        same &= Bits(a[row]) == Bits(expectedA[row]) && Bits(b[row]) == Bits(expectedB[row]);
                    SelfTestHost.Check(same, "repeated AC RHS: one exact factorization serves distinct drives with cold-solve bit parity");
                    if (a.Length > 0) a[0] = 42;
                }
                // Mutating the original assembly must not mutate the owned
                // coefficient snapshot used to decide whether LU is reusable.
                var before = factors;
                system.Real[0] += .25;
                double[] real, imaginary;
                AcRepeatedRightHandSides.Solve(system, ref factors, out real, out imaginary);
                SelfTestHost.Check(!ReferenceEquals(before, factors),
                    "repeated AC RHS: changed borrowed coefficient triggers refactor, not stale factor reuse");
                double[] expectedReal, expectedImaginary;
                AcAnalysis.SolveComplex(system, out expectedReal, out expectedImaginary);
                bool matched = true;
                for (int i = 0; i < n; i++) matched &= real[i] == expectedReal[i] && imaginary[i] == expectedImaginary[i];
                before = factors;
                // An independent assembly with identical coefficients may reuse
                // factors even though neither array is reference-equal.
                system.Real = (double[])system.Real.Clone(); system.Imaginary = (double[])system.Imaginary.Clone();
                AcRepeatedRightHandSides.Solve(system, ref factors, out real, out imaginary);
                matched &= ReferenceEquals(before, factors);
                system.Imaginary[0] = BitConverter.Int64BitsToDouble(long.MinValue);
                AcRepeatedRightHandSides.Solve(system, ref factors, out real, out imaginary);
                matched &= !ReferenceEquals(before, factors);
                SelfTestHost.Check(matched,
                    "repeated AC RHS: independent identical arrays reuse, coefficient changes including signed zero do not");
                before = factors;
                var singular = new AcSystem { Order = n, Real = new double[n * n], Imaginary = new double[n * n],
                    BReal = new double[n], BImaginary = new double[n] };
                bool refused = false;
                try { AcRepeatedRightHandSides.Solve(singular, ref factors, out real, out imaginary); }
                catch (SingularMatrixException) { refused = true; }
                SelfTestHost.Check(refused && ReferenceEquals(before, factors),
                    "repeated AC RHS: failed changed matrix publishes no replacement factors");
            }
        }
        private static long Bits(double value) { return BitConverter.DoubleToInt64Bits(value); }
    }
}
