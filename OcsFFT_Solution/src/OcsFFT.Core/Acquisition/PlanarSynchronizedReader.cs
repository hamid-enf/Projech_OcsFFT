using System;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>One synchronized contiguous block. A gap or overflow before
    /// the block is reported separately; estimated does not certify wire time.</summary>
    public sealed class PlanarSynchronizedBlock
    {
        public readonly double[][] Planes;
        public readonly long StartG;
        public readonly long SkippedSamples;
        public readonly int SkippedGapEvents;
        public readonly bool Overflowed, GapAfter, Estimated;
        public readonly double SampleRateHz;
        internal PlanarSynchronizedBlock(double[][] planes, long start, long skipped,
            int gaps, bool overflowed, bool gapAfter, bool estimated, double rate)
        {
            Planes = planes; StartG = start; SkippedSamples = skipped; SkippedGapEvents = gaps;
            Overflowed = overflowed; GapAfter = gapAfter; Estimated = estimated; SampleRateHz = rate;
        }
        public int Count { get { return Planes[0].Length; } }
    }

    /// <summary>
    /// Single-owner, synchronized reader over all planes. Each Read copies at
    /// most 65536 samples per plane under the store writer gate. Sources must
    /// not be read/reset by another consumer until this reader is retired.
    /// Gap/overflow metadata must be handled before using the returned samples.
    /// The checks and source updates are not atomic with future ingest, and do
    /// not establish physical continuity or a certified device index.
    /// </summary>
    public sealed class PlanarSynchronizedReader
    {
        private readonly PlanarLiveSession _session;
        private readonly PlanarChannelStreamSource[] _sources;
        private readonly long _generation, _epoch, _calibration, _rateTransitions;
        private readonly object _clock;
        private readonly double _expectedRate;
        private long _cursor;
        private bool _failed;

        public PlanarSynchronizedReader(PlanarLiveSession session, PlanarChannelStreamSource[] sourcesByPlane,
            double expectedRate)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (sourcesByPlane == null || sourcesByPlane.Length != session.PlaneCount)
                throw new ArgumentException("Exactly one source per plane is required.", "sourcesByPlane");
            if (!(expectedRate > 0) || double.IsInfinity(expectedRate))
                throw new ArgumentOutOfRangeException("expectedRate");
            _session = session;
            _sources = (PlanarChannelStreamSource[])sourcesByPlane.Clone();
            _expectedRate = expectedRate;
            if (_sources[0] == null) throw new ArgumentException("Source must not be null.", "sourcesByPlane");
            _cursor = _sources[0].CursorGOrUninitialized;
            _epoch = _sources[0].WireEpoch;
            _clock = _sources[0].WireClockIdentity;
            if (_sources.Length > 1 && _clock == null)
                throw new ArgumentException("A shared clock identity is required.", "sourcesByPlane");
            _generation = session.Store.CaptureSnapshot().Generation;
            _calibration = session.Store.CalibrationTransitions;
            _rateTransitions = session.Store.RateTransitionsAccepted;
            RequireHealthy();
        }

        private void RequireHealthy()
        {
            var store = _session.Store;
            if (_session.RejectedFrames != 0 || _session.FaultCount != 0 || store.IsFaulted
                || store.CaptureSnapshot().Generation != _generation
                || store.CalibrationTransitions != _calibration || store.RateTransitionsAccepted != _rateTransitions
                || store.RateTransitionsRejected != 0)
                throw new InvalidOperationException("Planar synchronized reader observed an ingress, generation, calibration or rate fault.");
            for (int p = 0; p < _sources.Length; p++)
            {
                var source = _sources[p];
                if (source == null || !object.ReferenceEquals(source.Session, _session) || source.PlaneIndex != p
                    || source.CursorGOrUninitialized != _cursor || source.WireEpoch != _epoch
                    || !object.ReferenceEquals(source.WireClockIdentity, _clock) || !source.WireIndexApproximatelyVerified)
                    throw new InvalidOperationException("Planar synchronized source identity, cursor, clock or epoch changed.");
                double rate = source.SampleRateHz;
                if (!(rate > 0) || double.IsInfinity(rate) || Math.Abs(rate - _expectedRate) > _expectedRate * 1e-9)
                    throw new InvalidOperationException("Planar synchronized source rate does not match the active grid.");
            }
        }

        public PlanarSynchronizedBlock Read(int maxCount)
        {
            if (_failed) throw new InvalidOperationException("The planar synchronized reader has been retired.");
            if (maxCount < 1 || maxCount > PlanarAcquisitionStore.MaxSynchronizedDisplayPoints)
                throw new ArgumentOutOfRangeException("maxCount");
            try
            {
                RequireHealthy();
                var planes = new double[_sources.Length][];
                for (int p = 0; p < planes.Length; p++) planes[p] = new double[maxCount];
                long next = _cursor, start, skipped, published;
                int gaps; bool overflowed, gapAfter, estimated; double rate;
                int count = _session.Store.TryCopySynchronizedContiguousSegment(ref next, planes, maxCount,
                    out start, out skipped, out gaps, out overflowed, out gapAfter, out rate, out estimated, out published);
                RequireHealthy();
                if (count > 0 && (!(rate > 0) || double.IsInfinity(rate)
                    || Math.Abs(rate - _expectedRate) > _expectedRate * 1e-9))
                    throw new InvalidOperationException("Planar synchronized block rate does not match the active grid.");
                for (int p = 0; p < planes.Length; p++)
                {
                    for (int i = 0; i < count; i++)
                        if (double.IsNaN(planes[p][i]) || double.IsInfinity(planes[p][i]))
                            throw new InvalidOperationException("Planar synchronized block has invalid samples or calibration.");
                    if (count != maxCount) Array.Resize(ref planes[p], count);
                }
                if (next != _cursor)
                {
                    for (int p = 0; p < _sources.Length; p++)
                        _sources[p].ApplySynchronizedRead(_cursor, next, count, skipped, gaps, overflowed);
                    _cursor = next;
                }
                return new PlanarSynchronizedBlock(planes, count > 0 ? start : -1L,
                    skipped, gaps, overflowed, gapAfter, estimated || _session.SampleIndexEstimated, count > 0 ? rate : 0);
            }
            catch { _failed = true; throw; }
        }
    }
}
