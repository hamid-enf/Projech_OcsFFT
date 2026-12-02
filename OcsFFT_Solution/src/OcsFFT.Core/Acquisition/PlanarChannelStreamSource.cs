// =====================================================================
// ENF OcsFFT — Core / Acquisition / PlanarChannelStreamSource.cs
// ---------------------------------------------------------------------
// Phase 3: Unified lockstep planar stream adapter.
// Exposes one plane of a live PlanarLiveSession as an
// IWireIndexedSampleSource + ILiveSampleSource + IBufferedSampleSource,
// reading directly from PlanarAcquisitionStore with zero DeviceStreamSource
// / StreamPump / PumpedSampleSource staging rings.
// =====================================================================

using System;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Lockstep stream view over a single plane of a <see cref="PlanarLiveSession"/>.
    /// Reads contiguous calibrated segments straight from <see cref="PlanarAcquisitionStore"/>
    /// on the shared 64-bit wire index G, preserving GapLedger breaks and zero-alloc
    /// reused-buffer draining.
    /// </summary>
    public sealed class PlanarChannelStreamSource : IWireIndexedSampleSource, IBufferedSampleSource, ILiveSampleSource
    {
        private readonly PlanarLiveSession _session;
        private readonly IAcquisitionDevice _device;
        private readonly int _planeIndex;
        private readonly string _channelId;
        private readonly double _configuredRateHz;
        private readonly object _gate = new object();

        private long _cursorG = -1L;
        private long _emittedTotal;
        private long _wireEpoch;
        private long _acknowledgedRateTransitions;
        private long _gapEvents;
        private long _gapSamples;
        private long _overflowDroppedSamples;
        private long _observedWaitFrames;
        private double[] _scratch = new double[4096];

        public PlanarChannelStreamSource(
            PlanarLiveSession session,
            IAcquisitionDevice device,
            int planeIndex,
            string channelId,
            double configuredRateHz)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (planeIndex < 0 || planeIndex >= session.PlaneCount)
                throw new ArgumentOutOfRangeException("planeIndex");
            if (string.IsNullOrWhiteSpace(channelId))
                throw new ArgumentException("Channel ID is required.", "channelId");
            if (!(configuredRateHz > 0.0) || double.IsNaN(configuredRateHz) || double.IsInfinity(configuredRateHz))
                throw new ArgumentOutOfRangeException("configuredRateHz");

            _session = session;
            _device = device;
            _planeIndex = planeIndex;
            _channelId = channelId;
            _configuredRateHz = configuredRateHz;
            if (session.Store.IsSeeded)
                _cursorG = session.Store.FirstValidG;
        }

        public PlanarLiveSession Session { get { return _session; } }
        public int PlaneIndex { get { return _planeIndex; } }
        public string ChannelId { get { return _channelId; } }

        public bool IsFromDevice(IAcquisitionDevice device)
        {
            return device != null && _session.IsForDevice(device);
        }

        public double SampleRateHz
        {
            get
            {
                double sr = _session.Store.SampleRateHz;
                return sr > 0.0 ? sr : _configuredRateHz;
            }
        }

        public long SamplesEmitted
        {
            get { return Volatile.Read(ref _emittedTotal); }
        }

        public long EmitWireIndex
        {
            get
            {
                lock (_gate)
                {
                    if (_cursorG >= 0L) return _cursorG;
                    return _session.Store.FirstValidG;
                }
            }
        }

        /// <summary>Actual cursor, or -1 before the first indexed read/advance.
        /// Unlike EmitWireIndex this does not substitute the store's current
        /// first retained index, which could hide eviction before first use.</summary>
        public long CursorGOrUninitialized
        {
            get { lock (_gate) { return _cursorG; } }
        }

        public int BufferedCount
        {
            get
            {
                long pub = _session.Store.PublishedG;
                long cur;
                lock (_gate)
                {
                    if (_cursorG >= 0L) cur = _cursorG;
                    else
                    {
                        long first = _session.Store.FirstValidG;
                        cur = first;
                    }
                }
                long diff = pub - cur;
                if (diff <= 0L) return 0;
                return diff > int.MaxValue ? int.MaxValue : (int)diff;
            }
        }

        public int GapCount
        {
            get
            {
                long v = Interlocked.Read(ref _gapEvents);
                return v > int.MaxValue ? int.MaxValue : (int)v;
            }
        }

        public long GapSamples { get { return Interlocked.Read(ref _gapSamples); } }
        public long OverflowDroppedSamples { get { return Interlocked.Read(ref _overflowDroppedSamples); } }
        public long ObservedRateChanges
        {
            get
            {
                long d = _session.Store.RateTransitionsAccepted - Volatile.Read(ref _acknowledgedRateTransitions);
                return d > 0L ? d : 0L;
            }
        }

        public bool IndexIntegrityAnomaly
        {
            get
            {
                return _session.SampleIndexEstimated
                    || _session.Store.SampleIndexEstimated
                    || _session.RejectedFrames != 0
                    || _session.FaultCount != 0
                    || _session.Store.IsFaulted
                    || _session.Store.RateTransitionsAccepted != Volatile.Read(ref _acknowledgedRateTransitions)
                    || _session.Store.RateTransitionsRejected != 0;
            }
        }

        public object WireClockIdentity
        {
            get
            {
                var domains = _device as IDeviceChannelClockDomains;
                return domains != null ? domains.ClockIdentityForChannel(_channelId) : _session.Store;
            }
        }

        public long WireEpoch
        {
            get { lock (_gate) { return _wireEpoch; } }
        }

        public long NextWireIndex
        {
            get { return EmitWireIndex; }
        }

        public bool WireIndexVerified
        {
            get
            {
                return !_session.SampleIndexEstimated
                    && !_session.Store.SampleIndexEstimated
                    && _session.RejectedFrames == 0
                    && _session.FaultCount == 0
                    && !_session.Store.IsFaulted
                    && _session.Store.RateTransitionsAccepted == Volatile.Read(ref _acknowledgedRateTransitions)
                    && _session.Store.RateTransitionsRejected == 0;
            }
        }

        public bool WireIndexApproximatelyVerified
        {
            get
            {
                return !_session.Store.IsFaulted
                    && _session.RejectedFrames == 0
                    && _session.FaultCount == 0
                    && _session.Store.RateTransitionsAccepted == Volatile.Read(ref _acknowledgedRateTransitions)
                    && _session.Store.RateTransitionsRejected == 0;
            }
        }

        public void SyncCursorTo(long g)
        {
            lock (_gate)
            {
                if (g > _cursorG) _cursorG = g;
            }
        }

        // A coordinated planar reader owns all participating sources while it
        // copies one shared-G block. Update the same accounting as Generate;
        // this method is not a multi-source atomic transaction.
        internal void ApplySynchronizedRead(long expectedCursor, long nextCursor, int count,
            long skippedSamples, int skippedEvents, bool overflowed)
        {
            lock (_gate)
            {
                if (_cursorG != expectedCursor || nextCursor < 0 || count < 0
                    || skippedSamples < 0 || skippedEvents < 0)
                    throw new InvalidOperationException("Planar source cursor changed during a synchronized read.");
                _cursorG = nextCursor;
                if (count > 0) Interlocked.Add(ref _emittedTotal, count);
                if (skippedEvents > 0) Interlocked.Add(ref _gapEvents, skippedEvents);
                if (skippedSamples > 0) Interlocked.Add(ref _gapSamples, skippedSamples);
                if (overflowed && skippedSamples > 0) Interlocked.Add(ref _overflowDroppedSamples, skippedSamples);
            }
        }

        public int GenerateInto(double[] buffer, int maxCount)
        {
            long wireStart;
            bool holeCapped;
            return GenerateIntoSegments(buffer, maxCount, out wireStart, out holeCapped);
        }

        /// <summary>Compatibility read. A returned block is bounded to one
        /// rate epoch; SampleRateHz is the latest live rate, not necessarily
        /// the historical block's rate. Use GenerateIntoRateSegment when the
        /// per-block rate or a rate seam must be distinguished from a gap.</summary>
        public int GenerateIntoSegments(double[] buffer, int maxCount, out long wireStart, out bool holeCapped)
        {
            bool ignoredRateBoundary; double ignoredRate;
            return GenerateIntoRateSegment(buffer, maxCount, out wireStart, out holeCapped,
                out ignoredRateBoundary, out ignoredRate);
        }

        /// <summary>Returns one bounded rate epoch with its actual rate and
        /// separate gap/rate end flags. Neither flag certifies wire timing.
        /// As before, this source owns a single mutable cursor.</summary>
        public int GenerateIntoRateSegment(double[] buffer, int maxCount, out long wireStart,
            out bool holeCapped, out bool rateCapped, out double sampleRateHz)
        {
            wireStart = 0L;
            holeCapped = false;
            rateCapped = false;
            sampleRateHz = 0.0;
            if (buffer == null || maxCount <= 0) return 0;
            if (maxCount > buffer.Length) maxCount = buffer.Length;

            lock (_gate)
            {
                long gapSamplesSkipped;
                int gapEventsSkipped;
                bool overflowed;
                bool est;
                long pubG;
                long remaining;

                int got = _session.Store.TryCopyNextContiguousCalibratedSegment(
                    _planeIndex,
                    ref _cursorG,
                    buffer,
                    maxCount,
                    out wireStart,
                    out gapSamplesSkipped,
                    out gapEventsSkipped,
                    out overflowed,
                    out holeCapped,
                    out rateCapped,
                    out sampleRateHz,
                    out est,
                    out pubG,
                    out remaining);

                if (gapEventsSkipped > 0) Interlocked.Add(ref _gapEvents, gapEventsSkipped);
                if (gapSamplesSkipped > 0) Interlocked.Add(ref _gapSamples, gapSamplesSkipped);
                if (overflowed && gapSamplesSkipped > 0) Interlocked.Add(ref _overflowDroppedSamples, gapSamplesSkipped);
                if (got > 0) Interlocked.Add(ref _emittedTotal, got);
                return got;
            }
        }

        public double[] GenerateWireSegment(int count, out long wireStartIndex)
        {
            wireStartIndex = 0L;
            if (count <= 0) return new double[0];
            lock (_gate)
            {
                if (_scratch.Length < count)
                    _scratch = new double[count];
                bool holeCapped;
                int got = GenerateIntoSegments(_scratch, count, out wireStartIndex, out holeCapped);
                if (got <= 0) return new double[0];
                var result = new double[got];
                Array.Copy(_scratch, 0, result, 0, got);
                return result;
            }
        }

        public double[] Generate(int count)
        {
            long wireStart;
            return GenerateWireSegment(count, out wireStart);
        }

        public void Reset()
        {
            lock (_gate)
            {
                _cursorG = _session.Store.PublishedG;
                _wireEpoch++;
                Volatile.Write(ref _acknowledgedRateTransitions, _session.Store.RateTransitionsAccepted);
            }
        }

        public bool WaitForData(int timeoutMs)
        {
            if (BufferedCount > 0) return true;
            return _session.WaitForNewFrame(ref _observedWaitFrames, timeoutMs);
        }
    }
}
