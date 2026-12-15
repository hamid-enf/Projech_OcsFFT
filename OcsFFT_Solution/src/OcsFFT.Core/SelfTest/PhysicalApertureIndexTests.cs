using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalApertureIndexTests
    {
        public static void Run()
        {
            EmptyInventory();
            ExactAndNearby();
            Ambiguity();
            NegativeCoordinates();
            ExhaustiveAgreement();
            Refusals();
        }

        private static void EmptyInventory()
        {
            var index = new PhysicalApertureIndex(Array.Empty<(double, double, double)>(), .00005);
            SelfTestHost.Check(!index.FindUnique(0, 0, 0, out int match) && match == -1,
                "empty aperture inventory cannot invent a compatible hole");
        }

        private static void ExactAndNearby()
        {
            const double tolerance = .00005;
            var index = new PhysicalApertureIndex(new[] { (0.0, 0.0, 0.0) }, tolerance);
            SelfTestHost.Check(index.FindUnique(0, 0, 0, out int exact) && exact == 0,
                "indexed aperture lookup finds the original exact coordinate");
            SelfTestHost.Check(index.FindUnique(tolerance, 0, 0, out int edge) && edge == 0,
                "indexed aperture lookup preserves inclusive tolerance boundary");
            SelfTestHost.Check(index.FindUnique(-tolerance, -tolerance, -tolerance, out int corner) && corner == 0,
                "indexed broad phase retains exact axis-aligned tolerance semantics");
            SelfTestHost.Check(!index.FindUnique(Math.BitIncrement(tolerance), 0, 0, out _),
                "index does not enlarge exact tolerance at positive boundary");
            SelfTestHost.Check(!index.FindUnique(-Math.BitIncrement(tolerance), 0, 0, out _),
                "index does not enlarge exact tolerance at negative boundary");
        }

        private static void Ambiguity()
        {
            const double tolerance = .00005;
            var duplicate = new PhysicalApertureIndex(new[] { (0.0, 0.0, 0.0), (0.0, 0.0, 0.0) }, tolerance);
            SelfTestHost.Check(!duplicate.FindUnique(0, 0, 0, out int match) && match == -1,
                "duplicate aperture locations are ambiguous, not an arbitrary first match");
            var acrossBins = new PhysicalApertureIndex(new[]
            {
                (-tolerance * .75, 0.0, 0.0),
                (tolerance * .75, 0.0, 0.0)
            }, tolerance);
            SelfTestHost.Check(!acrossBins.FindUnique(0, 0, 0, out _),
                "ambiguity across different spatial bins remains a refusal");
        }

        private static void NegativeCoordinates()
        {
            const double tolerance = .00005;
            var points = new[]
            {
                (-.15, -.08, -.001),
                (-.10, .08, -.001),
                (.15, -.08, -.001),
                (.10, .08, -.001)
            };
            var index = new PhysicalApertureIndex(points, tolerance);
            for (int number = 0; number < points.Length; number++)
            {
                var point = points[number];
                SelfTestHost.Check(index.FindUnique(point.Item1, point.Item2, point.Item3, out int match) && match == number,
                    "negative and positive board quadrants preserve original aperture identity");
            }
        }

        private static void ExhaustiveAgreement()
        {
            const double tolerance = .00005;
            var points = Enumerable.Range(0, 320)
                .Select(number => (
                    X: -.1 + (number % 32) * .00254,
                    Y: -.03 + (number / 32) * .00254,
                    Z: -.001))
                .ToArray();
            var index = new PhysicalApertureIndex(points, tolerance);
            foreach (var point in points)
            {
                foreach (double offset in new[] { -1.01, -1.0, -.5, 0, .5, 1.0, 1.01 })
                {
                    double x = point.X + offset * tolerance;
                    double y = point.Y - offset * tolerance;
                    double z = point.Z;
                    var expected = points.Select((value, number) => (value, number))
                        .Where(item => Math.Abs(item.value.X - x) <= tolerance
                            && Math.Abs(item.value.Y - y) <= tolerance
                            && Math.Abs(item.value.Z - z) <= tolerance)
                        .Select(item => item.number)
                        .ToArray();
                    bool found = index.FindUnique(x, y, z, out int actual);
                    SelfTestHost.Check(found == (expected.Length == 1),
                        "spatial broad phase agrees with original exhaustive aperture predicate");
                    if (found)
                        SelfTestHost.Check(actual == expected[0], "spatial lookup retains exact original hole index");
                }
            }
        }

        private static void Refusals()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(
                () => new PhysicalApertureIndex(null, .00005),
                "null aperture inventory is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => new PhysicalApertureIndex(Array.Empty<(double, double, double)>(), 0),
                "zero aperture tolerance is refused");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => new PhysicalApertureIndex(new[] { (double.NaN, 0.0, 0.0) }, .00005),
                "nonfinite aperture coordinate is refused");
            var index = new PhysicalApertureIndex(new[] { (0.0, 0.0, 0.0) }, .00005);
            SelfTestHost.CheckThrows<ArgumentException>(
                () => index.FindUnique(double.PositiveInfinity, 0, 0, out _),
                "nonfinite lead query is refused rather than quantized");
        }
    }
}
