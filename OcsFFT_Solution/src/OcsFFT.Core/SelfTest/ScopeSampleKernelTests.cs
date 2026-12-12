using System;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ScopeSampleKernelTests
    {
        public static void Run()
        {
            foreach (int count in new[] { 0, 1, 2, 17, 256, 1025 })
            {
                var time = new double[count];
                for (int i = 0; i < count; i++)
                    time[i] = i * i * .001 - .2;
                foreach (double threshold in new[] { double.NegativeInfinity, -.200000000001, -.2,
                    -.199999999999, -.001, 0, .1, 1, 100, double.PositiveInfinity })
                {
                    int lower = 0, upper = 0;
                    while (lower < count && time[lower] < threshold) lower++;
                    while (upper < count && time[upper] <= threshold) upper++;
                    SelfTestHost.Check(ScopeSampleKernels.LowerBound(time, threshold) == lower &&
                        ScopeSampleKernels.UpperBound(time, threshold) == upper,
                        "scope optimization: logarithmic crop boundaries match original comparisons on nonuniform time axes");
                }
                for (int i = 0; i < count; i++)
                    SelfTestHost.Check(ScopeSampleKernels.LowerBound(time, time[i]) == i &&
                        ScopeSampleKernels.UpperBound(time, time[i]) == i + 1,
                        "scope optimization: exact sample boundary is included without interpolation or off-by-one loss");
            }
            int width = Vector<double>.Count;
            for (int count = 0; count <= 4 * width + 3; count++)
                foreach (double trigger in new[] { 0.0, -.125, 1.25, 1e8 })
                {
                    var input = new double[count + 4];
                    var vector = new double[count + 6];
                    var scalar = new double[count + 6];
                    for (int i = 0; i < input.Length; i++) input[i] = i * .125;
                    Array.Fill(vector, -123.25); Array.Fill(scalar, -123.25);
                    ScopeSampleKernels.CopyRelativeTimes(input.AsSpan(1, count), scalar.AsSpan(2, count), trigger, false);
                    ScopeSampleKernels.CopyRelativeTimes(input.AsSpan(1, count), vector.AsSpan(2, count), trigger, true);
                    bool same = true;
                    for (int i = 0; i < scalar.Length; i++)
                        same &= BitConverter.DoubleToInt64Bits(scalar[i]) == BitConverter.DoubleToInt64Bits(vector[i]);
                    for (int i = 0; i < input.Length; i++) same &= input[i] == i * .125;
                    SelfTestHost.Check(same && vector[0] == -123.25 && vector[vector.Length - 1] == -123.25,
                        "scope SIMD: relative time copy matches scalar including unaligned slices, vector tails and input/output guards");
                }
        }
    }
}
