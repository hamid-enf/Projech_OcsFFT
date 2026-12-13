using System;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ComplexBlockAssemblyTests
    {
        internal static void Run()
        {
            foreach (int n in new[] { 1, 2, 9, 17, 33 })
            {
                var real = new double[n * n];
                var imaginary = new double[n * n];
                var block = new double[2 * n, 2 * n];
                for (int row = 0; row < n; row++)
                    for (int col = 0; col < n; col++)
                    {
                        int k = row * n + col;
                        real[k] = row == col ? n + 2 : ((row + col) % 5 - 2) * .125;
                        imaginary[k] = ((row + 2 * col) % 7 - 3) * .0625;
                        if (k % 3 == 0) imaginary[k] = 0.0;
                        if (k % 5 == 0) imaginary[k] = BitConverter.Int64BitsToDouble(long.MinValue);
                        block[row, col] = real[k];
                        block[row, col + n] = -imaginary[k];
                        block[row + n, col] = imaginary[k];
                        block[row + n, col + n] = real[k];
                    }
                var originalReal = (double[])real.Clone();
                var originalImaginary = (double[])imaginary.Clone();
                var reference = new DenseLu(2 * n); reference.SetMatrix(block);
                var scalar = new DenseLu(2 * n); scalar.SetComplexBlockMatrix(real, imaginary, false);
                var vector = new DenseLu(2 * n); vector.SetComplexBlockMatrix(real, imaginary, true);
                bool same = true;
                for (int row = 0; row < 2 * n; row++)
                    for (int col = 0; col < 2 * n; col++)
                        same &= Bits(reference.GetMatrix(row, col)) == Bits(scalar.GetMatrix(row, col)) &&
                            Bits(reference.GetMatrix(row, col)) == Bits(vector.GetMatrix(row, col));
                SelfTestHost.Check(same,
                    "direct complex block assembly: scalar/SIMD and original rectangular copy match every entry including signed zeros");
                var rhs = new double[2 * n];
                for (int i = 0; i < rhs.Length; i++) rhs[i] = (i % 5 - 2) * .125;
                reference.Factor(); scalar.Factor(); vector.Factor();
                var expected = reference.Solve(rhs); var a = scalar.Solve(rhs); var b = vector.Solve(rhs);
                for (int i = 0; i < expected.Length; i++)
                    same &= Bits(a[i]) == Bits(expected[i]) && Bits(b[i]) == Bits(expected[i]);
                for (int i = 0; i < real.Length; i++)
                    same &= Bits(real[i]) == Bits(originalReal[i]) && Bits(imaginary[i]) == Bits(originalImaginary[i]);
                SelfTestHost.Check(same, "direct complex block assembly: LU solve matches old path and never modifies borrowed AC buffers");
                vector.SetComplexBlockMatrix(real, imaginary);
                SelfTestHost.Check(!vector.IsFactored, "direct complex block assembly: reassembly invalidates previous factors");
            }
            foreach (int count in new[] { 0, 1, Vector<double>.Count * 2 + 3 })
            {
                var input = new double[count + 2];
                var a = new double[count + 4]; var b = new double[count + 4];
                for (int i = 0; i < input.Length; i++)
                    input[i] = i % 2 == 0 ? 0.0 : BitConverter.Int64BitsToDouble(long.MinValue);
                Array.Fill(a, 13.25); Array.Fill(b, 13.25);
                DenseRowKernels.CopyNegated(input.AsSpan(1, count), a.AsSpan(2, count), false);
                DenseRowKernels.CopyNegated(input.AsSpan(1, count), b.AsSpan(2, count), true);
                bool same = true;
                for (int i = 0; i < a.Length; i++) same &= Bits(a[i]) == Bits(b[i]);
                for (int i = 0; i < count; i++) same &= Bits(b[i + 2]) == Bits(-input[i + 1]);
                SelfTestHost.Check(same && b[0] == 13.25 && b[b.Length - 1] == 13.25,
                    "SIMD sign copy: unaligned vector tails, signed zeros and outside-slice guards match scalar negation");
            }
            foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                bool refused = false;
                try { new DenseLu(4).SetComplexBlockMatrix(new double[4], new[] { 0.0, invalid, 0.0, 0.0 }); }
                catch (ArgumentException ex) { refused = ex.Message.Contains("[0,3]"); }
                SelfTestHost.Check(refused, "direct complex block assembly: nonfinite imaginary input retains original block error coordinates");
            }
        }
        private static long Bits(double value) { return BitConverter.DoubleToInt64Bits(value); }
    }
}
