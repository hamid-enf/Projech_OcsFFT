using System;
using System.Numerics;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>
    /// Allocation-free per-element row arithmetic for the existing dense solver.
    /// SIMD is used only for independent lanes, never a reordered dot product.
    /// Scalar tails and a hardware-independent fallback use the identical law.
    /// </summary>
    internal static class DenseRowOperations
    {
        internal static void Divide(double[] row, int start, int count, double divisor)
        {
            RequireRange(row, start, count);
            if (!double.IsFinite(divisor) || divisor == 0)
                throw new ArgumentException("A finite nonzero row divisor is required.");
            int end = start + count;
            int index = start;
            if (Vector.IsHardwareAccelerated && count >= Vector<double>.Count * 2)
            {
                var scale = new Vector<double>(divisor);
                int vectorEnd = end - Vector<double>.Count;
                for (; index <= vectorEnd; index += Vector<double>.Count)
                {
                    var values = new Vector<double>(row, index);
                    (values / scale).CopyTo(row, index);
                }
            }
            for (; index < end; index++)
                row[index] /= divisor;
        }

        internal static void SubtractScaled(
            double[] target,
            double[] source,
            int start,
            int count,
            double multiplier)
        {
            RequireRange(target, start, count);
            RequireRange(source, start, count);
            if (!double.IsFinite(multiplier))
                throw new ArgumentException("A finite elimination multiplier is required.");
            int end = start + count;
            int index = start;
            if (Vector.IsHardwareAccelerated && count >= Vector<double>.Count * 2)
            {
                var factor = new Vector<double>(multiplier);
                int vectorEnd = end - Vector<double>.Count;
                for (; index <= vectorEnd; index += Vector<double>.Count)
                {
                    var left = new Vector<double>(target, index);
                    var right = new Vector<double>(source, index);
                    (left - factor * right).CopyTo(target, index);
                }
            }
            for (; index < end; index++)
                target[index] -= multiplier * source[index];
        }

        private static void RequireRange(double[] row, int start, int count)
        {
            if (row == null)
                throw new ArgumentNullException(nameof(row));
            if (start < 0 || count < 0 || start > row.Length - count)
                throw new ArgumentException("Row slice must lie inside its owning array.");
        }
    }
}
