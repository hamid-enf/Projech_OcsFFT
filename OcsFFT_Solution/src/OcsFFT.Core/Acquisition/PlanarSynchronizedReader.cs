using System;
using System.Collections.Generic;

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

        /// <summary>Create an independent block when samples must outlive a
        /// borrowed callback. Metadata and exact plane lengths are preserved.</summary>
        public PlanarSynchronizedBlock CopyOwned()
        {
            var copy = new double[Planes.Length][];
            for (int p = 0; p < copy.Length; p++) copy[p] = (double[])Planes[p].Clone();
            return new PlanarSynchronizedBlock(copy, StartG, SkippedSamples, SkippedGapEvents,
                Overflowed, GapAfter, Estimated, SampleRateHz);
        }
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
        private bool _failed, _inBorrowedCallback;
        // Single-owner scratch. Only the callback API exposes its contents,
        // and only until that callback returns. Ordinary Read remains owned.
        private double[][] _borrowedBuffers;
        // One additional exact short size, reused only inside callbacks. A
        // different short length replaces it; the largest scratch survives.
        private double[][] _borrowedShortBuffers;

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

        /// <summary>Read up to count contiguous samples in bounded copies.
        /// Stops at a known gap or the currently available tail. If a new
        /// gap/overrun appears between copies, fail instead of joining epochs.
        /// Source cursors already advanced by earlier copies are not rolled
        /// back on failure. Peak aggregate array payload can approach twice
        /// the 64 MiB request limit while the result is assembled.</summary>
        public PlanarSynchronizedBlock ReadContiguous(int count)
        {
            return ReadContiguous(count, null);
        }

        // Internal seam for deterministic ingress interleaving tests.
        internal PlanarSynchronizedBlock ReadContiguous(int count, Action<int> afterCopy)
        {
            if (_inBorrowedCallback) throw new InvalidOperationException("Reentrant synchronized reads are not allowed.");
            const long aggregatePayloadLimit = 64L * 1024 * 1024;
            if (count < 1 || (long)count * _sources.Length > aggregatePayloadLimit / sizeof(double))
                throw new ArgumentOutOfRangeException("count", "Synchronized aggregate exceeds the 64 MiB sample-payload limit.");
            int chunkLimit = PlanarAcquisitionStore.MaxSynchronizedDisplayPoints;
            if (count <= chunkLimit) return Read(count);
            var parts = new List<PlanarSynchronizedBlock>();
            int total = 0;
            bool estimated = false;
            PlanarSynchronizedBlock first = null, last = null;
            try
            {
                while (total < count)
                {
                    int request = Math.Min(chunkLimit, count - total);
                    var part = Read(request);
                    if (afterCopy != null) afterCopy(parts.Count);
                    if (first == null) first = part;
                    else if (part.Overflowed || part.SkippedSamples > 0 || part.SkippedGapEvents > 0
                        || (part.Count > 0 && part.StartG != first.StartG + total))
                        throw new InvalidOperationException("Synchronized aggregate encountered a gap or overrun between copies.");
                    estimated |= part.Estimated;
                    last = part;
                    if (part.Count == 0) break;
                    parts.Add(part);
                    total += part.Count;
                    if (part.Count < request || part.GapAfter) break;
                }
                if (parts.Count == 0) return first;
                if (parts.Count == 1)
                    return new PlanarSynchronizedBlock(first.Planes, first.StartG, first.SkippedSamples,
                        first.SkippedGapEvents, first.Overflowed, last.GapAfter, estimated, first.SampleRateHz);
                var planes = new double[_sources.Length][];
                for (int p = 0; p < planes.Length; p++)
                {
                    planes[p] = new double[total];
                    int offset = 0;
                    foreach (var part in parts)
                    {
                        Array.Copy(part.Planes[p], 0, planes[p], offset, part.Count);
                        offset += part.Count;
                    }
                }
                return new PlanarSynchronizedBlock(planes, first.StartG, first.SkippedSamples,
                    first.SkippedGapEvents, first.Overflowed, last.GapAfter, estimated, first.SampleRateHz);
            }
            catch { _failed = true; throw; }
        }

        /// <summary>Read a block owned by the caller; later reads do not
        /// change its planes. This is the retention-safe default.</summary>
        public PlanarSynchronizedBlock Read(int maxCount)
        {
            return ReadCore(maxCount, false);
        }

        /// <summary>Read and synchronously consume a block whose plane arrays
        /// are borrowed and writable only until the callback returns. Copy
        /// any samples that must be retained; neither the block nor its
        /// planes may be used afterwards. A short block is exact-length, not
        /// padded. The reader retains its largest input scratch and one
        /// additional exact short-size cache per plane until it is released;
        /// changing short lengths can still allocate. A callback exception
        /// retires the reader because the cursor was already advanced and
        /// consumption may have been partial. Reentrant reads and concurrent
        /// ownership are not supported.</summary>
        public void ConsumeNext(int maxCount, Action<PlanarSynchronizedBlock> consume)
        {
            if (consume == null) throw new ArgumentNullException("consume");
            var block = ReadCore(maxCount, true);
            _inBorrowedCallback = true;
            try { consume(block); }
            catch { _failed = true; throw; }
            finally { _inBorrowedCallback = false; }
        }

        private PlanarSynchronizedBlock ReadCore(int maxCount, bool borrowed)
        {
            if (_inBorrowedCallback) throw new InvalidOperationException("Reentrant synchronized reads are not allowed.");
            if (_failed) throw new InvalidOperationException("The planar synchronized reader has been retired.");
            if (maxCount < 1 || maxCount > PlanarAcquisitionStore.MaxSynchronizedDisplayPoints)
                throw new ArgumentOutOfRangeException("maxCount");
            try
            {
                RequireHealthy();
                double[][] planes;
                long next = _cursor, start, skipped, published;
                int gaps, count; bool overflowed, gapAfter, estimated; double rate;
                if (borrowed)
                {
                    planes = new double[_sources.Length][];
                    // Preserve the largest scratch across occasional short
                    // tails; otherwise each short request would evict the
                    // full-slice arrays and recreate them on the next tick.
                    if (_borrowedBuffers == null || _borrowedBuffers[0].Length < maxCount)
                    {
                        _borrowedBuffers = new double[_sources.Length][];
                        for (int p = 0; p < planes.Length; p++) _borrowedBuffers[p] = new double[maxCount];
                    }
                    for (int p = 0; p < planes.Length; p++) planes[p] = _borrowedBuffers[p];
                    count = _session.Store.TryCopySynchronizedContiguousSegment(ref next, planes, maxCount,
                        out start, out skipped, out gaps, out overflowed, out gapAfter, out rate, out estimated, out published);
                }
                else
                {
                    // The store plans a bounded count, allocates outside the
                    // writer gate, and repeats the copy decision under that
                    // gate. The second pass supplies data and metadata.
                    count = _session.Store.CopySynchronizedContiguousSegmentOwned(ref next, maxCount, out planes,
                        out start, out skipped, out gaps, out overflowed, out gapAfter, out rate, out estimated, out published);
                }
                RequireHealthy();
                if (count > 0 && (!(rate > 0) || double.IsInfinity(rate)
                    || Math.Abs(rate - _expectedRate) > _expectedRate * 1e-9))
                    throw new InvalidOperationException("Planar synchronized block rate does not match the active grid.");
                if (borrowed && count > 0 && count != planes[0].Length
                    && (_borrowedShortBuffers == null || _borrowedShortBuffers[0].Length != count))
                {
                    _borrowedShortBuffers = new double[_sources.Length][];
                    for (int p = 0; p < _borrowedShortBuffers.Length; p++)
                        _borrowedShortBuffers[p] = new double[count];
                }
                for (int p = 0; p < planes.Length; p++)
                {
                    for (int i = 0; i < count; i++)
                        if (double.IsNaN(planes[p][i]) || double.IsInfinity(planes[p][i]))
                            throw new InvalidOperationException("Planar synchronized block has invalid samples or calibration.");
                    // Keep the largest scratch while presenting exact-length
                    // planes. The one short-size cache is also borrowed;
                    // subsequent callbacks may overwrite it.
                    if (borrowed && count != planes[p].Length)
                    {
                        if (count == 0) planes[p] = Array.Empty<double>();
                        else
                        {
                            Array.Copy(planes[p], _borrowedShortBuffers[p], count);
                            planes[p] = _borrowedShortBuffers[p];
                        }
                    }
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
