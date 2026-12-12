using System;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class ScopeSampleKernels
    {
        // Caller has validated a strictly increasing finite time axis. Return
        // insertion positions, including 0/Length, without inventing samples.
        internal static int LowerBound(ReadOnlySpan<double> time, double value)
        {
            int lo = 0, hi = time.Length;
            while (lo < hi)
            {
                int middle = lo + (hi - lo) / 2;
                if (time[middle] < value) lo = middle + 1;
                else hi = middle;
            }
            return lo;
        }
        internal static int UpperBound(ReadOnlySpan<double> time, double value)
        {
            // The previous backwards crop used >, which never removes a
            // sample when a derived right boundary is NaN.
            if (double.IsNaN(value)) return time.Length;
            int lo = 0, hi = time.Length;
            while (lo < hi)
            {
                int middle = lo + (hi - lo) / 2;
                if (time[middle] <= value) lo = middle + 1;
                else hi = middle;
            }
            return lo;
        }
        internal static void CopyRelativeTimes(ReadOnlySpan<double> input, Span<double> output, double trigger,
            bool allowSimd = true)
        {
            if (input.Length != output.Length)
                throw new ArgumentException("Time input/output windows must have the same length.");
            // Disjoint acquisition output, not an in-place overlapping shift.
            int i = 0, width = Vector<double>.Count;
            if (allowSimd && Vector.IsHardwareAccelerated && input.Length >= 2 * width)
            {
                var offset = new Vector<double>(trigger);
                for (; i <= input.Length - width; i += width)
                    (new Vector<double>(input.Slice(i, width)) - offset).CopyTo(output.Slice(i, width));
            }
            for (; i < input.Length; i++)
                output[i] = input[i] - trigger;
        }
    }
}
