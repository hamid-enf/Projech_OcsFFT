using System;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class DenseRowKernels
    {
        // Independent columns only: no horizontal reduction or reordered pivot
        // selection. Explicit multiply then subtract; no fused FMA intrinsic.
        internal static void SubtractScaled(Span<double> target, ReadOnlySpan<double> source,
            double factor, bool allowSimd = true)
        {
            if (target.Length != source.Length)
                throw new ArgumentException("Dense row lengths must match.");
            int offset = 0;
            int width = Vector<double>.Count;
            if (allowSimd && Vector.IsHardwareAccelerated && target.Length >= 2 * width)
            {
                var multiplier = new Vector<double>(factor);
                int end = target.Length - width;
                for (; offset <= end; offset += width)
                {
                    var left = new Vector<double>(target.Slice(offset, width));
                    var right = new Vector<double>(source.Slice(offset, width));
                    var product = multiplier * right;
                    (left - product).CopyTo(target.Slice(offset, width));
                }
            }
            for (; offset < target.Length; offset++)
                target[offset] -= factor * source[offset];
        }
        internal static void CopyNegated(ReadOnlySpan<double> source, Span<double> target, bool allowSimd = true)
        {
            if (source.Length != target.Length)
                throw new ArgumentException("Dense row lengths must match.");
            int offset = 0, width = Vector<double>.Count;
            if (allowSimd && Vector.IsHardwareAccelerated && source.Length >= 2 * width)
            {
                // Toggle the sign bit, not 0 - x: subtraction would fail to
                // negate positive zero to negative zero on some runtimes.
                var sign = new Vector<double>(BitConverter.Int64BitsToDouble(long.MinValue));
                for (; offset <= source.Length - width; offset += width)
                    (new Vector<double>(source.Slice(offset, width)) ^ sign).CopyTo(target.Slice(offset, width));
            }
            for (; offset < source.Length; offset++)
                target[offset] = -source[offset];
        }
        internal static void Swap(Span<double> first, Span<double> second, bool allowSimd = true)
        {
            if (first.Length != second.Length)
                throw new ArgumentException("Dense row lengths must match.");
            int offset = 0;
            int width = Vector<double>.Count;
            if (allowSimd && Vector.IsHardwareAccelerated && first.Length >= 2 * width)
                for (; offset <= first.Length - width; offset += width)
                {
                    var a = new Vector<double>(first.Slice(offset, width));
                    var b = new Vector<double>(second.Slice(offset, width));
                    b.CopyTo(first.Slice(offset, width));
                    a.CopyTo(second.Slice(offset, width));
                }
            for (; offset < first.Length; offset++)
            {
                double value = first[offset];
                first[offset] = second[offset];
                second[offset] = value;
            }
        }
    }
}
