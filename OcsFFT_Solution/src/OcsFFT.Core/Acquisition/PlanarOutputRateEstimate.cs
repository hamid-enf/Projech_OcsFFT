using System;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Converts aggregate ingested raw plane samples to an approximate number
    /// of processed-grid points. This is telemetry only: direct planar reads
    /// are window-based, so it is not a count of rendered points, captured
    /// events or physical samples received. Caller owns the counter. Partial
    /// output groups are carried across calls and retired on a shape change.
    /// </summary>
    public sealed class PlanarOutputRateEstimate
    {
        private long _groupSize;
        private int _planes;
        private long _remainder;

        public void Reset()
        {
            _groupSize = 0;
            _planes = 0;
            _remainder = 0;
        }

        public long Add(long aggregateRawSamples, int planeCount, long rawPerOutput)
        {
            if (aggregateRawSamples < 0) throw new ArgumentOutOfRangeException("aggregateRawSamples");
            if (planeCount < 1) throw new ArgumentOutOfRangeException("planeCount");
            if (rawPerOutput < 1 || rawPerOutput > long.MaxValue / planeCount)
                throw new ArgumentOutOfRangeException("rawPerOutput");
            long group = rawPerOutput * planeCount;
            if (_groupSize != group || _planes != planeCount)
            {
                _groupSize = group;
                _planes = planeCount;
                _remainder = 0;
            }
            long groups = aggregateRawSamples / group;
            long partial = aggregateRawSamples % group;
            if (partial >= group - _remainder)
            {
                if (groups < long.MaxValue) groups++;
                _remainder = partial - (group - _remainder);
            }
            else _remainder += partial;
            return groups > long.MaxValue / planeCount ? long.MaxValue : groups * planeCount;
        }
    }
}
