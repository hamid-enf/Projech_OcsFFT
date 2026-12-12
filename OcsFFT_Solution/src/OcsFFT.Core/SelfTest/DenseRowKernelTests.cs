using System;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class DenseRowKernelTests
    {
        public static void Run()
        {
            int width = Vector<double>.Count;
            for (int count = 0; count <= 4 * width + 3; count++)
                foreach (double factor in new[] { 0.0, 1.0, -1.0, .125, -3.25 })
                {
                    var source = new double[count + 5];
                    var scalar = new double[count + 5];
                    for (int i = 0; i < source.Length; i++)
                    {
                        source[i] = (i - 7) * .125;
                        scalar[i] = (i + 3) * .25;
                    }
                    var accelerated = (double[])scalar.Clone();
                    var savedSource = (double[])source.Clone();
                    DenseRowKernels.SubtractScaled(scalar.AsSpan(2, count), source.AsSpan(1, count), factor, false);
                    DenseRowKernels.SubtractScaled(accelerated.AsSpan(2, count), source.AsSpan(1, count), factor, true);
                    bool same = true;
                    for (int i = 0; i < scalar.Length; i++)
                        same &= BitConverter.DoubleToInt64Bits(scalar[i]) == BitConverter.DoubleToInt64Bits(accelerated[i]) &&
                            source[i] == savedSource[i];
                    SelfTestHost.Check(same, "dense SIMD: scaled row update matches scalar, including unaligned slices, tails and untouched guards");
                    var a = (double[])source.Clone();
                    var b = (double[])scalar.Clone();
                    DenseRowKernels.Swap(a.AsSpan(1, count), b.AsSpan(2, count));
                    bool swapped = true;
                    for (int i = 0; i < a.Length; i++)
                    {
                        swapped &= a[i] == (i >= 1 && i < count + 1 ? scalar[i + 1] : source[i]);
                        swapped &= b[i] == (i >= 2 && i < count + 2 ? source[i - 1] : scalar[i]);
                    }
                    SelfTestHost.Check(swapped, "dense SIMD: pivot row exchange preserves every value and outside-slice guard");
                }
            // Exercise the actual LU integration above the SIMD threshold;
            // choose a known solution rather than trusting a second LU copy.
            foreach (int n in new[] { 17, 32, 65 })
            {
                var matrix = new double[n, n];
                var rhs = new double[n];
                var expected = new double[n];
                for (int c = 0; c < n; c++)
                    expected[c] = (c % 5 - 2) * .25;
                for (int r = 0; r < n; r++)
                    for (int c = 0; c < n; c++)
                    {
                        matrix[r, c] = r == c ? n + 2 : ((r + c) % 3 - 1) * .125;
                        rhs[r] += matrix[r, c] * expected[c];
                    }
                // Force a pivot exchange without changing the known solution.
                for (int c = 0; c < n; c++)
                {
                    double value = matrix[0, c];
                    matrix[0, c] = matrix[n - 1, c];
                    matrix[n - 1, c] = value;
                }
                double saved = rhs[0]; rhs[0] = rhs[n - 1]; rhs[n - 1] = saved;
                var lu = new DenseLu(n);
                lu.SetMatrix(matrix);
                lu.Factor();
                var result = lu.Solve(rhs);
                double error = 0;
                for (int i = 0; i < n; i++)
                    error = Math.Max(error, Math.Abs(result[i] - expected[i]));
                SelfTestHost.Check(error < 1e-12 && DenseLu.ResidualNorm(matrix, result, rhs) < 1e-10,
                    "dense SIMD: integrated wide LU with row pivot reproduces known solution and original-matrix residual");
            }
        }
    }
}
