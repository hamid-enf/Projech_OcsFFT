using System;
using System.Linq;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core
{
    internal static class DenseRowOperationsTests
    {
        public static void Run()
        {
            DivisionMatchesScalar();
            EliminationMatchesScalar();
            SlicesPreserveNeighbors();
            SourceRemainsUnchanged();
            ZeroLengthAndLastColumn();
            NumericalExtremes();
            SameRowArithmetic();
            RefusesInvalidSlices();
        }

        private static int[] Lengths()
        {
            int width = Vector<double>.Count;
            return new[]
            {
                0,
                1,
                2,
                width - 1,
                width,
                width + 1,
                2 * width - 1,
                2 * width,
                2 * width + 1,
                3 * width + 3,
                31,
                64,
                79,
                159,
                160
            }.Distinct().OrderBy(value => value).ToArray();
        }

        private static double[] Values(int length)
        {
            var row = new double[length];
            for (int index = 0; index < length; index++)
                row[index] = (index % 2 == 0 ? 1 : -1) * (index + .125) / 17;
            return row;
        }

        private static void DivisionMatchesScalar()
        {
            foreach (int length in Lengths())
            {
                foreach (double divisor in new[] { 1.0, -1.0, .125, 3.75, 10000.0 })
                {
                    var actual = Values(length);
                    var expected = (double[])actual.Clone();
                    for (int index = 0; index < length; index++)
                        expected[index] /= divisor;
                    DenseRowOperations.Divide(actual, 0, length, divisor);
                    for (int index = 0; index < length; index++)
                    {
                        SelfTestHost.Check(Near(actual[index], expected[index]),
                            "dense row division agrees with scalar per-lane operation at length " + length + " index " + index);
                    }
                }
            }
        }

        private static void EliminationMatchesScalar()
        {
            foreach (int length in Lengths())
            {
                foreach (double multiplier in new[] { 0.0, 1.0, -1.0, .25, -3.75 })
                {
                    var source = Values(length);
                    var actual = Values(length);
                    for (int index = 0; index < length; index++)
                        actual[index] = actual[index] * .875 + .003;
                    var expected = (double[])actual.Clone();
                    for (int index = 0; index < length; index++)
                        expected[index] -= multiplier * source[index];
                    DenseRowOperations.SubtractScaled(actual, source, 0, length, multiplier);
                    for (int index = 0; index < length; index++)
                    {
                        SelfTestHost.Check(Near(actual[index], expected[index]),
                            "dense elimination agrees with scalar per-lane operation at length " + length + " index " + index);
                    }
                }
            }
        }

        private static void SlicesPreserveNeighbors()
        {
            foreach (int length in Lengths().Where(value => value > 0))
            {
                var original = Values(length + 6);
                var divided = (double[])original.Clone();
                DenseRowOperations.Divide(divided, 3, length, 7);
                for (int index = 0; index < divided.Length; index++)
                {
                    bool inSlice = index >= 3 && index < length + 3;
                    double expected = inSlice ? original[index] / 7 : original[index];
                    SelfTestHost.Check(Near(divided[index], expected), "division respects unaligned row slice and sentinels");
                }
                var source = Values(length + 6);
                var subtracted = (double[])original.Clone();
                DenseRowOperations.SubtractScaled(subtracted, source, 3, length, -.75);
                for (int index = 0; index < subtracted.Length; index++)
                {
                    bool inSlice = index >= 3 && index < length + 3;
                    double expected = inSlice ? original[index] + .75 * source[index] : original[index];
                    SelfTestHost.Check(Near(subtracted[index], expected), "elimination respects unaligned row slice and sentinels");
                }
            }
        }

        private static void SourceRemainsUnchanged()
        {
            foreach (int length in Lengths())
            {
                var source = Values(length);
                var saved = (double[])source.Clone();
                var target = new double[length];
                DenseRowOperations.SubtractScaled(target, source, 0, length, 1.25);
                SelfTestHost.Check(source.SequenceEqual(saved), "elimination never modifies its pivot/source row");
                SelfTestHost.Check(!ReferenceEquals(source, target), "elimination uses caller-owned distinct target storage");
            }
        }

        private static void ZeroLengthAndLastColumn()
        {
            var empty = Array.Empty<double>();
            DenseRowOperations.Divide(empty, 0, 0, 1);
            DenseRowOperations.SubtractScaled(empty, empty, 0, 0, 1);
            SelfTestHost.Check(empty.Length == 0, "empty row slice is a valid no-op");
            var row = Values(17);
            var saved = (double[])row.Clone();
            DenseRowOperations.Divide(row, row.Length, 0, 3);
            DenseRowOperations.SubtractScaled(row, saved, row.Length, 0, 3);
            SelfTestHost.Check(row.SequenceEqual(saved), "final-pivot zero-length elimination does not touch memory");
            DenseRowOperations.Divide(row, row.Length - 1, 1, 2);
            SelfTestHost.Check(row.Take(row.Length - 1).SequenceEqual(saved.Take(saved.Length - 1)),
                "single last-column division does not change previous columns");
            SelfTestHost.Check(row[row.Length - 1] == saved[saved.Length - 1] / 2,
                "single last-column division computes the requested element");
        }

        private static void NumericalExtremes()
        {
            double[] values =
            {
                0,
                -0.0,
                double.Epsilon,
                -double.Epsilon,
                1e-250,
                -1e-250,
                1e-100,
                -1e-100,
                1,
                -1,
                1e100,
                -1e100,
                1e250,
                -1e250
            };
            var actual = values.Concat(values).ToArray();
            var expected = (double[])actual.Clone();
            for (int index = 0; index < expected.Length; index++)
                expected[index] /= 2;
            DenseRowOperations.Divide(actual, 0, actual.Length, 2);
            for (int index = 0; index < actual.Length; index++)
                SelfTestHost.Check(actual[index] == expected[index], "row division preserves scalar underflow/extreme-value semantics");
            var target = values.Concat(values).ToArray();
            var source = values.Concat(values).ToArray();
            DenseRowOperations.SubtractScaled(target, source, 0, target.Length, 1);
            SelfTestHost.Check(target.All(value => value == 0), "identical finite rows cancel without a SIMD reduction error");
        }

        private static void SameRowArithmetic()
        {
            var row = Values(79);
            var expected = row.Select(value => value - .25 * value).ToArray();
            DenseRowOperations.SubtractScaled(row, row, 0, row.Length, .25);
            for (int index = 0; index < row.Length; index++)
                SelfTestHost.Check(Near(row[index], expected[index]), "same-slice aliasing uses each original lane exactly once");
        }

        private static void RefusesInvalidSlices()
        {
            var row = Values(17);
            SelfTestHost.CheckThrows<ArgumentNullException>(
                () => DenseRowOperations.Divide(null, 0, 0, 1),
                "null division storage is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => DenseRowOperations.Divide(row, -1, 1, 1),
                "negative slice start is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => DenseRowOperations.Divide(row, 0, -1, 1),
                "negative slice count is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => DenseRowOperations.Divide(row, 16, 2, 1),
                "slice beyond row storage is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => DenseRowOperations.Divide(row, 0, 17, 0),
                "zero row normalization divisor is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => DenseRowOperations.Divide(row, 0, 17, double.NaN),
                "nonfinite row normalization divisor is refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(
                () => DenseRowOperations.SubtractScaled(row, null, 0, 17, 1),
                "null pivot row is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => DenseRowOperations.SubtractScaled(row, new double[3], 0, 17, 1),
                "source row slice must also be inside its storage");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => DenseRowOperations.SubtractScaled(row, row, 0, 17, double.PositiveInfinity),
                "nonfinite elimination multiplier is refused");
        }

        private static bool Near(double actual, double expected)
        {
            return actual == expected || Math.Abs(actual - expected) <= 1e-14 * Math.Max(1, Math.Abs(expected));
        }
    }
}
