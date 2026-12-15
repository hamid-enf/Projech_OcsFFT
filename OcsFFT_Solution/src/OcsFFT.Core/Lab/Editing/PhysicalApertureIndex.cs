using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Broad-phase lookup for existing fixed package seating. Exact coordinate
    /// checks remain the final authority; bins never quantize a lead position.
    /// The result is ambiguous when more than one aperture fits, just as in the
    /// original exhaustive search. Querying performs no list/array allocation.
    /// </summary>
    internal sealed class PhysicalApertureIndex
    {
        private readonly (double X, double Y, double Z)[] _points;
        private readonly Dictionary<(long X, long Y, long Z), List<int>> _bins;
        private readonly double _tolerance;

        internal PhysicalApertureIndex(
            IEnumerable<(double X, double Y, double Z)> points,
            double tolerance)
        {
            if (points == null)
                throw new ArgumentNullException(nameof(points));
            if (!double.IsFinite(tolerance) || tolerance < 1e-9 || tolerance > .1)
                throw new ArgumentException("A bounded positive aperture tolerance is required.");
            _tolerance = tolerance;
            _points = points.ToArray();
            _bins = new Dictionary<(long X, long Y, long Z), List<int>>();
            for (int index = 0; index < _points.Length; index++)
            {
                var point = _points[index];
                RequirePoint(point.X, point.Y, point.Z);
                var key = Bin(point.X, point.Y, point.Z);
                if (!_bins.TryGetValue(key, out var members))
                {
                    members = new List<int>();
                    _bins.Add(key, members);
                }
                members.Add(index);
            }
        }

        internal bool FindUnique(double x, double y, double z, out int index)
        {
            RequirePoint(x, y, z);
            index = -1;
            var center = Bin(x, y, z);
            for (long dx = -1; dx <= 1; dx++)
            {
                for (long dy = -1; dy <= 1; dy++)
                {
                    for (long dz = -1; dz <= 1; dz++)
                    {
                        var key = (center.X + dx, center.Y + dy, center.Z + dz);
                        if (!_bins.TryGetValue(key, out var members))
                            continue;
                        foreach (int candidate in members)
                        {
                            var point = _points[candidate];
                            if (Math.Abs(point.X - x) > _tolerance
                                || Math.Abs(point.Y - y) > _tolerance
                                || Math.Abs(point.Z - z) > _tolerance)
                                continue;
                            if (index >= 0)
                            {
                                index = -1;
                                return false;
                            }
                            index = candidate;
                        }
                    }
                }
            }
            return index >= 0;
        }

        private (long X, long Y, long Z) Bin(double x, double y, double z)
        {
            return (
                (long)Math.Floor(x / (2 * _tolerance)),
                (long)Math.Floor(y / (2 * _tolerance)),
                (long)Math.Floor(z / (2 * _tolerance)));
        }

        private static void RequirePoint(double x, double y, double z)
        {
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z)
                || Math.Abs(x) > 1 || Math.Abs(y) > 1 || Math.Abs(z) > 1)
                throw new ArgumentException("Finite aperture coordinates within the supported bench are required.");
        }
    }
}
