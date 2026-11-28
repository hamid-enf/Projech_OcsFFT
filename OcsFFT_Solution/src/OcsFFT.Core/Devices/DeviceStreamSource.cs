// =====================================================================
// ENF OcsFFT — Core / Devices / DeviceStreamSource.cs
// ---------------------------------------------------------------------------
// R115 (Epoch 2, App adoption): the bridge that lets a workbench instrument
// live on the official device border. A running IAcquisitionDevice PUSHES
// frames (worker thread); the instruments PULL (ISampleSource.Generate on
// the UI tick) — this class is the honest meeting point, the same LIVE-
// STREAM contract as SerialTapSource:
//
//   * Generate returns WHAT HAS ARRIVED, up to count — possibly fewer,
//     possibly none; the next tick continues. No sample is fabricated,
//     none is duplicated;
//   * a bounded ring smooths push bursts; if the consumer cannot keep up
//     the OLDEST samples are dropped and COUNTED (OverflowDroppedSamples)
//     — never silently;
//   * first-index discontinuities in the incoming frames are counted as
//     gaps (GapCount / GapSamples) with the same semantics as the wire:
//     a gap is detected only when a LATER frame carries a higher index
//     (a tail loss stays invisible until the 2.6 end marker exists);
//   * a frame starting BELOW the expected index is overlapping data —
//     skipped whole and counted (DuplicatesSkipped), never re-fed;
//   * thread-safe: pushes and pulls may race freely.
//
// This is a LIVE source, not a deterministic one: chunk sizes vary with
// arrival (the ISampleSource contract allows this "where the source allows
// it" — deterministic replay is FileBackend's job, feeding this same class).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;   // R33: the R20 wait/pulse law (WaitForData) landed without it — the Core build has been dark since T-50 (the compile-fix round's own confession)
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Devices
{
    /// <summary>R251c note: the interface list is LAW — the first R251c
    /// build carried GenerateInto but NOT the IBufferedSampleSource
    /// declaration, the scope's `as` cast returned null and the ENTIRE
    /// zero-alloc slice path never engaged (the board ran the old code;
    /// ENF's battery caught it with 'DeviceStreamSource IS the buffered
    /// source' FAILING). The static check pins this line now.</summary>
    // R-8G-5: legacy path — PlanarLiveSession is now sole source (report #1). Will be removed after #1/#4 complete.
    public sealed class DeviceStreamSource : IWireIndexedSampleSource, IBufferedSampleSource, ILiveSampleSource, IDisposable
    {
        /// <summary>Default ring capacity: 256k samples per channel.</summary>
        public const int DefaultCapacity = 1 << 18;

        private readonly IAcquisitionDevice _device;
        private readonly Enf.OcsFFT.Core.Acquisition.PlanarLiveSession _planarSession;
        private readonly string _channelId;
        private readonly double[] _ring;
        private readonly object _gate = new object();

        private long _appended;      // samples written into the ring (monotonic)
        private long _drained;       // samples removed (Generate + overflow drops)
        private long _emitted;       // samples handed out by Generate
        private long _framesReceived;
        private long _nextIndex;     // expected next FirstSampleIndex
        private bool _sawIndex;
        private long _wireEpoch;
        private int _gapCount;
        private long _gapSamples;
        private bool _gapCountSaturated, _gapSamplesSaturated;
        private long _invalidIndexFrames, _invalidIndexSamples;
        private bool _invalidIndexCountersSaturated;
        private long _estimatedIndexFrames;
        private bool _estimatedIndexFramesSaturated;
        private long _overflowDropped;
        private long _duplicatesSkipped;

        // R742: the lossless leg. When a recorder is attached, every
        // frame's samples are committed HERE -- inside OnFrame, under
        // the same gate that appends to the ring, BEFORE the ring's
        // own overflow check can discard anything. That ordering is the
        // entire guarantee: by the time _overflowDropped can move, the
        // samples are already in the store. Null (the default) costs
        // one reference test per frame.
        private LosslessCaptureStore _recorder;
        // R283: the deep-record leg runs at ingress, before the bounded display
        // ring can evict samples. It is separate from the legacy R742 RAM/disk
        // capture store and carries the original device index.
        private Action<long, double[], int> _recordSink;
        private bool _recordAcceptsEstimated;
        private long _recordOfferedSamples;
        private long _recordSinkFaults;
        private long _recordUnindexedSamples;
        private long _recordPreAttachOverflowDropped;
        private bool _recordOfferedSaturated;
        private bool _recordSinkFaultsSaturated;
        private bool _recordUnindexedSaturated;
        private double _sampleRateHz;
        private double _lastFrameRateHz;
        private bool _hasFrameRate;
        private long _invalidRateMetadataFrames;
        private long _observedRateChanges;
        private bool _disposed;

        // R282ac (the segment ledger — his «چشمک» bench, the remaining 20%):
        // the wire holes the tap COUNTS must also be VISIBLE to the
        // consumer. The received-count grid sewed them shut — a lost
        // datagram (or a tap overflow) landed the post-gap chunk
        // contiguously behind the pre-gap tail, so the mirror fed a SEWN
        // stream and the trace showed a phase jump instead of an honest
        // gap. The ledger records, per hole, the local append index where
        // the post-hole segment starts and its TRUE device index; the
        // segment pull stops there, and EmitWireIndex carries the exact
        // wire position of the next sample to emit — the mirror feed lands
        // every chunk at its own true x. The sewn Generate/GenerateInto
        // contracts are UNCHANGED (the R115/R251c laws and their console
        // battery); the ledger only ADDS the truth alongside.
        private readonly Queue<long> _segLocal = new Queue<long>();
        private readonly Queue<long> _segWire = new Queue<long>();
        private long _wireCursorLocal;   // the local index the wire accounting has reached
        private long _emitWire;          // the device index of the sample at the read pointer
        private bool _emitWireArmed;
        private long _synchronizedSkippedSamples;
        private long _compatibilityPauseSkippedSamples;

        /// <summary>Bridge one channel of a running device. The sample-rate
        /// hint is what Generate consumers see until real frames arrive.</summary>
        public DeviceStreamSource(IAcquisitionDevice device, string channelId,
            double sampleRateHz, int capacity)
            : this(device, channelId, sampleRateHz, capacity, null)
        {
        }

        /// <summary>When a session is provided, receive calibrated values
        /// copied from its planar store instead of device legacy frames. The
        /// physical device still owns the clock identity and lifecycle.</summary>
        public DeviceStreamSource(IAcquisitionDevice device, string channelId,
            double sampleRateHz, int capacity, Enf.OcsFFT.Core.Acquisition.PlanarLiveSession planarSession)
        {
            if (device == null) throw new ArgumentNullException("device");
            if (planarSession != null && !planarSession.IsForDevice(device))
                throw new ArgumentException("Planar session must belong to the same device.", "planarSession");
            if (string.IsNullOrEmpty(channelId))
            {
                throw new ArgumentException("Channel id is required.", "channelId");
            }
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz", "Sample-rate hint must be > 0.");
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException("capacity", "Capacity must be >= 1.");
            }
            _device = device;
            _planarSession = planarSession;
            _channelId = channelId;
            _ring = new double[capacity];
            _sampleRateHz = sampleRateHz;
            if (_planarSession == null) _device.DataAvailable += OnFrame;
            else _planarSession.CalibratedDataAvailable += OnFrame;
        }

        /// <summary>R742: attach the lossless leg. Every sample this tap
        /// receives is committed to <paramref name="store"/> before the
        /// display ring's overflow check can refuse it. Pass null to stop
        /// recording; the store is not disposed here (the caller owns it,
        /// because it outlives a single run's tap).</summary>
        public void SetRecorder(LosslessCaptureStore store)
        {
            lock (_gate) { _recorder = store; }
        }

        /// <summary>R742: the attached recorder, or null.</summary>
        public LosslessCaptureStore Recorder
        {
            get { lock (_gate) { return _recorder; } }
        }

        /// <summary>
        /// R283: attach the deep-record sink at the frame boundary. Buffered
        /// samples are replayed by wire segment without advancing the display
        /// ring's read cursor; new frames cannot pass the gate until replay and
        /// publication are complete. This sink is exact-index only: after any
        /// estimated index is observed, uncertain buffered and later samples
        /// are withheld and counted. Use SetApproximateRecordSink with an
        /// ENFDEEP2 recorder to retain them without claiming exact positions.
        /// </summary>
        public void SetRecordSink(Action<long, double[], int> sink)
        {
            lock (_gate)
            {
                if (sink == null)
                {
                    _recordSink = null;
                    _recordAcceptsEstimated = false;
                    return;
                }
                if (_disposed) throw new ObjectDisposedException("DeviceStreamSource");
                if (_recordSink != null)
                {
                    if (object.ReferenceEquals(_recordSink, sink)) return;
                    throw new InvalidOperationException("A deep-record sink is already attached to this device tap.");
                }
                // Any overflow before this point happened before the disk sink
                // could see the frame. Later ring overflow is display-only.
                _recordPreAttachOverflowDropped = _overflowDropped;
                ReplayBufferedToRecordSinkLocked(sink);
                _recordSink = sink;
            }
        }

        /// <summary>Attach a recorder that declares the ENTIRE file's index
        /// grid uncertain. Exact-index sinks still reject estimated frames.</summary>
        public void SetApproximateRecordSink(Enf.OcsFFT.Core.Storage.DeepRecordStream recorder, int channel)
        {
            if (recorder == null) throw new ArgumentNullException("recorder");
            if (!recorder.ApproximateIndices) throw new ArgumentException("Approximate-index recorder required.", "recorder");
            if (channel < 0 || channel >= recorder.Channels) throw new ArgumentOutOfRangeException("channel");
            Action<long, double[], int> sink = delegate(long first, double[] values, int count)
            {
                recorder.Append(channel, first, values, count);
            };
            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException("DeviceStreamSource");
                if (_recordSink != null) throw new InvalidOperationException("A deep-record sink is already attached to this device tap.");
                _recordPreAttachOverflowDropped = _overflowDropped;
                _recordAcceptsEstimated = true;
                try
                {
                    ReplayBufferedToRecordSinkLocked(sink);
                    _recordSink = sink;
                }
                catch { _recordAcceptsEstimated = false; throw; }
            }
        }

        public long RecordOfferedSamples { get { lock (_gate) { return _recordOfferedSamples; } } }
        public long RecordSinkFaults { get { lock (_gate) { return _recordSinkFaults; } } }
        public long RecordUnindexedSamples { get { lock (_gate) { return _recordUnindexedSamples; } } }
        public long RecordPreAttachOverflowDropped { get { lock (_gate) { return _recordPreAttachOverflowDropped; } } }
        public bool RecordAccountingSaturated
        {
            get { lock (_gate) { return _recordOfferedSaturated || _recordSinkFaultsSaturated || _recordUnindexedSaturated; } }
        }

        // Caller owns _gate. This is a one-time startup replay: retain the
        // retained values and supplied device indices in the display ring,
        // including uncertain indices only for an ENFDEEP2 sink, splitting at
        // every recorded wire boundary. It must not call GenerateIntoSegments,
        // because that would steal the initial waveform from the scope.
        private void ReplayBufferedToRecordSinkLocked(Action<long, double[], int> sink)
        {
            if (_appended <= _drained) return;
            if (!_emitWireArmed || (!_recordAcceptsEstimated
                && (_estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated
                    || (_planarSession != null && _planarSession.SampleIndexEstimated))))
            {
                // The buffered prefix cannot be assigned a truthful shared
                // device index. Do not invent one or silently omit it from the
                // record account; the close verdict will remain INCOMPLETE.
                AddRecordCount(ref _recordUnindexedSamples,
                    _appended - _drained, ref _recordUnindexedSaturated);
                return;
            }
            const int SliceSamples = 4096;
            double[] slice = new double[Math.Min(SliceSamples, _ring.Length)];
            long[] localBoundaries = _segLocal.ToArray();
            long[] wireBoundaries = _segWire.ToArray();
            long local = _drained;
            long end = _appended;
            long wire = _emitWire;
            int boundary = 0;
            while (local < end)
            {
                while (boundary < localBoundaries.Length && localBoundaries[boundary] <= local)
                {
                    wire = wireBoundaries[boundary];
                    boundary++;
                }
                long available = end - local;
                if (boundary < localBoundaries.Length && localBoundaries[boundary] > local)
                    available = Math.Min(available, localBoundaries[boundary] - local);
                int count = (int)Math.Min((long)slice.Length, available);
                int read = (int)(local % _ring.Length);
                int first = Math.Min(count, _ring.Length - read);
                Array.Copy(_ring, read, slice, 0, first);
                if (first < count) Array.Copy(_ring, 0, slice, first, count - first);
                OfferRecordLocked(sink, wire, slice, count);
                local += count;
                wire += count;
            }
        }

        // Caller owns _gate. DeepRecordStream.Append only copies/enqueues; it
        // never performs file I/O on the receive callback.
        private void OfferRecordLocked(Action<long, double[], int> sink,
            long wireStartIndex, double[] samples, int count)
        {
            if (sink == null || samples == null || count <= 0) return;
            try
            {
                sink(wireStartIndex, samples, count);
                AddRecordCount(ref _recordOfferedSamples, count, ref _recordOfferedSaturated);
            }
            catch (Exception)
            {
                AddRecordCount(ref _recordSinkFaults, 1, ref _recordSinkFaultsSaturated);
            }
        }

        private static void AddRecordCount(ref long value, long amount, ref bool saturated)
        {
            if (amount <= 0) return;
            if (value > long.MaxValue - amount)
            {
                value = long.MaxValue;
                saturated = true;
            }
            else value += amount;
        }

        /// <summary>R32/V2 S2-03: the channel this ring serves — the
        /// honest name for the pump's stage-fault notices and the UI's
        /// one-line hint (read-only; the id is fixed at construction).
        /// </summary>
        public string ChannelId
        {
            get { return _channelId; }
        }

        /// <summary>Identity of the immutable subscription owner, not proof of
        /// freshness, continuity, calibration or physical signal accuracy.</summary>
        public bool IsFromDevice(IAcquisitionDevice device)
        {
            return device != null && object.ReferenceEquals(_device, device);
        }

        public double SampleRateHz
        {
            get { lock (_gate) { return _sampleRateHz; } }
        }

        /// <summary>Accepted frames whose rate metadata was absent, nonpositive
        /// or non-finite. Samples are retained; the last finite hint/rate is
        /// still exposed for compatibility but their timing is unverified.</summary>
        public long InvalidRateMetadataFrames
        {
            get { lock (_gate) { return _invalidRateMetadataFrames; } }
        }

        /// <summary>Transitions between distinct finite rates on accepted
        /// frames in one expectation epoch. This is not a physical rate test;
        /// the buffered stream cannot yet carry per-segment rates.</summary>
        public long ObservedRateChanges
        {
            get { lock (_gate) { return _observedRateChanges; } }
        }

        public long SamplesEmitted
        {
            get { lock (_gate) { return _emitted; } }
        }

        /// <summary>Samples arrived but not yet consumed.</summary>
        public int BufferedCount
        {
            get { lock (_gate) { return (int)(_appended - _drained); } }
        }

        public long FramesReceived
        {
            get { lock (_gate) { return _framesReceived; } }
        }

        /// <summary>Mid-stream discontinuities detected (see the class header
        /// for the exact semantics — tail losses are not detectable).</summary>
        public int GapCount
        {
            get { lock (_gate) { return _gapCount; } }
        }

        public long GapSamples
        {
            get { lock (_gate) { return _gapSamples; } }
        }

        /// <summary>True when cumulative gap diagnostics exceed their
        /// representable range. Their maximum values then mean "at least",
        /// never an exact count or a wrapped negative number.</summary>
        public bool GapCountSaturated
        {
            get { lock (_gate) { return _gapCountSaturated; } }
        }

        public bool GapSamplesSaturated
        {
            get { lock (_gate) { return _gapSamplesSaturated; } }
        }

        /// <summary>Frames and channel samples rejected whole because their
        /// index is negative or the exclusive end cannot fit in Int64. These
        /// are run-cumulative across Reset and may overlap later gap counts;
        /// never add them together as independent proven losses.</summary>
        public long InvalidIndexFrames
        {
            get { lock (_gate) { return _invalidIndexFrames; } }
        }

        public long InvalidIndexSamples
        {
            get { lock (_gate) { return _invalidIndexSamples; } }
        }

        public bool InvalidIndexCountersSaturated
        {
            get { lock (_gate) { return _invalidIndexCountersSaturated; } }
        }

        /// <summary>Frames whose producer position is explicitly estimated.
        /// This is not a count of lost frames or samples; retained across Reset.</summary>
        public long EstimatedIndexFrames
        {
            get { lock (_gate) { return _estimatedIndexFrames; } }
        }

        public bool EstimatedIndexFramesSaturated
        {
            get { lock (_gate) { return _estimatedIndexFramesSaturated; } }
        }

        /// <summary>At least one planar ingress frame was uncertain, rejected,
        /// or faulted. This is sticky for the entire session, including a lost
        /// final frame for which no later wire gap can expose the omission.</summary>
        public bool PlanarIngressIncomplete
        {
            get { return _planarSession != null && (_planarSession.SampleIndexEstimated
                || _planarSession.RejectedFrames != 0 || _planarSession.CompatibilityRejectedFrames != 0
                || _planarSession.FaultCount != 0); }
        }

        /// <summary>Known index rejection, estimated positions, or inexact
        /// accounting; false is not proof of continuous physical capture.</summary>
        public bool IndexIntegrityAnomaly
        {
            get { lock (_gate) { return PlanarIngressIncomplete || _invalidIndexFrames > 0 || _gapCountSaturated
                || _gapSamplesSaturated || _invalidIndexCountersSaturated
                || _estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated; } }
        }

        /// <summary>Samples dropped because the consumer could not keep up
        /// (the ring overflowed; the OLDEST went first, counted — never silent).</summary>
        public long OverflowDroppedSamples
        {
            get { lock (_gate) { return _overflowDropped; } }
        }

        /// <summary>Frames skipped whole because they started below the
        /// expected index (overlapping/replayed data — never re-fed).</summary>
        public long DuplicatesSkipped
        {
            get { lock (_gate) { return _duplicatesSkipped; } }
        }

        /// <summary>Per-channel samples intentionally bypassed while the M2
        /// planar compatibility bridge was paused (never counted as wire gaps).</summary>
        public long CompatibilityPauseSkippedSamples
        {
            get { lock (_gate) { return _compatibilityPauseSkippedSamples; } }
        }

        private void OnFrame(object sender, DeviceDataEventArgs e)
        {
            if (e == null || e.Frame == null) return;
            DeviceFrame frame = e.Frame;
            DeviceChannelData data = null;
            if (frame.Channels != null)
            {
                for (int i = 0; i < frame.Channels.Count; i++)
                {
                    DeviceChannelData candidate = frame.Channels[i];
                    if (candidate != null && candidate.ChannelId == _channelId)
                    {
                        data = candidate;
                        break;
                    }
                }
            }
            if (data == null || data.Analog == null || data.Analog.Length == 0) return;

            int total = data.Analog.Length;
            lock (_gate)
            {
                if (_disposed) return;
                _framesReceived++;
                if (frame.SampleIndexEstimated)
                {
                    if (_estimatedIndexFrames < long.MaxValue) _estimatedIndexFrames++;
                    else _estimatedIndexFramesSaturated = true;
                }

                long first = frame.FirstSampleIndex;
                // All downstream cursors use the exclusive end. Refuse an
                // invalid interval BEFORE rate, continuity or ring state can
                // change; count every withheld channel sample explicitly.
                if (first < 0 || first > long.MaxValue - total)
                {
                    if (_invalidIndexFrames < long.MaxValue) _invalidIndexFrames++;
                    else _invalidIndexCountersSaturated = true;
                    if (_invalidIndexSamples > long.MaxValue - total)
                    {
                        _invalidIndexSamples = long.MaxValue;
                        _invalidIndexCountersSaturated = true;
                    }
                    else _invalidIndexSamples += total;
                    AddRecordCount(ref _recordUnindexedSamples, total, ref _recordUnindexedSaturated);
                    // R742e: THE SAMPLES ARE REAL EVEN WHEN THE TIME STAMP IS
                    // NOT. This branch withholds a frame from the DISPLAY ring
                    // because its index would put it a billion samples from
                    // its neighbours -- a rendering decision. Dropping the
                    // samples themselves was a hole in the owner's law ("no
                    // data is lost, at any rate"): the board delivered them,
                    // they exist in this array and nowhere else, and the
                    // capture is the one consumer that does not need a usable
                    // time axis to store raw numbers.
                    //
                    // They are recorded at the tail with no index, and the
                    // report's Offered count includes them, so the count a
                    // user reads still equals what arrived.
                    if (_recorder != null)
                    {
                        _recorder.Append(data.Analog, total);
                    }
                    return;
                }
                // R742: COMMIT FIRST, before any branch below can refuse.
                // The samples exist right here and nowhere else in this
                // process; every path after this point is allowed to discard
                // for DISPLAY reasons, and none of them may take a sample
                // with it. One reference test when no recorder is attached.
                if (_recorder != null)
                {
                    _recorder.Append(data.Analog, total);
                }
                RebaseLocalIndicesIfNeeded(total);
                if (_sawIndex)
                {
                    if (first > _nextIndex)
                    {
                        long gap = first - _nextIndex;
                        long intentionalSkip = _planarSession != null
                            ? _planarSession.CompatibilityIntentionalSkipForResume(_nextIndex, first)
                            : 0L;
                        if (intentionalSkip > gap) intentionalSkip = gap;
                        if (intentionalSkip > 0)
                        {
                            if (_compatibilityPauseSkippedSamples > long.MaxValue - intentionalSkip)
                                _compatibilityPauseSkippedSamples = long.MaxValue;
                            else
                                _compatibilityPauseSkippedSamples += intentionalSkip;
                        }
                        long unaccountedGap = gap - intentionalSkip;
                        if (unaccountedGap > 0)
                        {
                            if (_gapCount < int.MaxValue) _gapCount++;
                            else _gapCountSaturated = true;
                            if (_gapSamples > long.MaxValue - unaccountedGap)
                            {
                                _gapSamples = long.MaxValue;
                                _gapSamplesSaturated = true;
                            }
                            else _gapSamples += unaccountedGap;
                        }
                        // R282ac: the hole's boundary rides the ledger when
                        // the ring still holds un-emitted samples (an empty
                        // ring re-arms the emit base instead — below)
                        if (_appended > _drained)
                        {
                            _segLocal.Enqueue(_appended);
                            _segWire.Enqueue(first);
                        }
                    }
                    else if (first < _nextIndex)
                    {
                        // Overlapping data (partial overlaps too, in v1):
                        // skipped whole, counted, never re-fed.
                        _duplicatesSkipped++;
                        return;
                    }
                }

                // R283: the accepted original frame reaches the deep recorder
                // BEFORE any display-ring size/truncation/eviction decision.
                if (!_recordAcceptsEstimated && (_estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated
                    || (_planarSession != null && _planarSession.SampleIndexEstimated)))
                {
                    // ENFDEEP1 cannot describe estimated positions. This
                    // applies to legacy and planar frames alike and remains
                    // sticky even if a later frame claims an exact index.
                    // Keep the display data; account each withheld sample.
                    if (_recordSink != null)
                        AddRecordCount(ref _recordUnindexedSamples, total, ref _recordUnindexedSaturated);
                }
                else OfferRecordLocked(_recordSink, first, data.Analog, total);

                // Only accepted frames may change timing metadata. Keep the
                // raw samples even if a rate is missing; expose the anomaly so
                // callers can refuse timing-sensitive work rather than silently
                // treating the compatibility fallback as a verified rate.
                double rate = frame.SampleRateHz;
                if (rate > 0.0 && !double.IsInfinity(rate))
                {
                    if (_hasFrameRate && rate != _lastFrameRateHz) _observedRateChanges++;
                    _hasFrameRate = true;
                    _lastFrameRateHz = rate;
                    _sampleRateHz = rate;
                }
                else _invalidRateMetadataFrames++;

                int capacity = _ring.Length;
                int n = total;
                int start = 0;
                if (n > capacity)
                {
                    // Absurd frame larger than the whole ring: keep its tail.
                    start = n - capacity;
                    _overflowDropped += start;
                    n = capacity;
                }
                if (start > 0 && _appended > _drained)
                {
                    // R282ac: the absurd frame's dropped head is a hole at the
                    // front of the kept tail — a boundary, not a rebase (the
                    // ring still holds older samples behind it)
                    _segLocal.Enqueue(_appended);
                    _segWire.Enqueue(first + start);
                }
                long buffered = _appended - _drained;
                if (buffered + n > capacity)
                {
                    long drop = buffered + n - capacity;
                    _drained += drop;
                    _overflowDropped += drop;
                    AdvanceWire(_drained);   // R282ac: the oldest left the ring — the ledger crosses with it
                }
                // R282ac: an append into an EMPTY un-emitted span re-arms the
                // emit base at the batch's own true device index — a hole that
                // fell below the read pointer needs no boundary (the pre-hole
                // samples are already consumed; the next emit must start at
                // the post-hole truth, never at a sewn continuation)
                if (_appended == _drained)
                {
                    _emitWireArmed = true;
                    _emitWire = first + start;
                    _wireCursorLocal = _drained;
                }
                // R64 (S2-11): two segment copies — the gate holds for two
                // memcpys, never a per-sample modulo+index loop (the old
                // shape charged the gate ~40 ms of every second at
                // 3.8 MS/s while the pump thread waited on it).
                int putPos = (int)(_appended % capacity);
                int putFirst = Math.Min(n, capacity - putPos);
                Array.Copy(data.Analog, start, _ring, putPos, putFirst);
                if (putFirst < n)
                {
                    Array.Copy(data.Analog, start + putFirst, _ring, 0, n - putFirst);
                }
                _appended += n;
                _nextIndex = first + total;
                _sawIndex = true;
                // R20 (V2 S5-01): the append notifies any live waiter under
                // the same gate — Monitor.Wait's memory model is the lock's
                // own (the check-then-wait above is atomic under _gate, so
                // an append can never slip between them and leave the
                // waiter sleeping on data that already arrived).
                Monitor.PulseAll(_gate);
            }
        }

        // The local ring coordinates need not share the wire's absolute
        // origin. Before they overflow, subtract a whole number of ring
        // rotations: modulo positions, buffered data and every pending wire
        // boundary are preserved. Caller holds _gate. This is not a wire
        // index rebase and cannot conceal a missing sample.
        private void RebaseLocalIndicesIfNeeded(int incoming)
        {
            if (_appended <= long.MaxValue - incoming) return;
            long shift = (_drained / _ring.Length) * (long)_ring.Length;
            if (shift <= 0) throw new InvalidOperationException("Invalid stream ring coordinates cannot be rebased.");
            _appended -= shift;
            _drained -= shift;
            if (_emitWireArmed) _wireCursorLocal -= shift;
            else _wireCursorLocal = 0;
            int boundaries = _segLocal.Count;
            for (int i = 0; i < boundaries; i++)
                _segLocal.Enqueue(_segLocal.Dequeue() - shift);
        }

        /// <summary>R20 (V2 S5-01 — the live-source law): the device wire
        /// is still arriving, so a dry Generate is "not yet", never
        /// "finished". The triggered capture family waits here between
        /// pulls instead of declaring exhaustion (a bench scope waits for
        /// its post-trigger samples); the caller slices its waits so a
        /// stop stays prompt. Data already buffered answers immediately;
        /// the pulse comes from OnFrame under this same gate.</summary>
        public bool WaitForData(int timeoutMs)
        {
            if (timeoutMs < 0) timeoutMs = 0;
            lock (_gate)
            {
                if (_disposed) return false;
                if (_appended > _drained) return true;
                return Monitor.Wait(_gate, timeoutMs);
            }
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            lock (_gate)
            {
                long buffered = _appended - _drained;
                int n = (int)Math.Min((long)count, buffered);
                if (n <= 0) return new double[0];
                EnsureEmissionFits(n);
                double[] result = new double[n];
                int capacity = _ring.Length;
                // R64 (S2-11): the drain twin — two segment copies under
                // the gate (the reader's side of the same law).
                int getPos = (int)(_drained % capacity);
                int getFirst = Math.Min(n, capacity - getPos);
                Array.Copy(_ring, getPos, result, 0, getFirst);
                if (getFirst < n)
                {
                    Array.Copy(_ring, 0, result, getFirst, n - getFirst);
                }
                _drained += n;
                _emitted += n;
                AdvanceWire(_drained);   // R282ac: the sewn path crosses holes silently — the ledger stays exact
                return result;
            }
        }

        /// <summary>R251c (the zero-alloc drain law): drain up to maxCount
        /// samples into the CALLER'S buffer — the live tick's fixed-slice
        /// path. Same lock, same ring, same accounting as Generate; zero
        /// allocation on both sides.</summary>
        public int GenerateInto(double[] buffer, int maxCount)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (maxCount < 0) throw new ArgumentOutOfRangeException("maxCount");
            if (maxCount > buffer.Length)
            {
                throw new ArgumentException(
                    "maxCount exceeds the buffer length.", "maxCount");
            }
            lock (_gate)
            {
                long buffered = _appended - _drained;
                int n = (int)Math.Min((long)maxCount, buffered);
                if (n <= 0) return 0;
                EnsureEmissionFits(n);
                int capacity = _ring.Length;
                // R64 (S2-11): the drain twin's two-segment law (see
                // Generate) — the gate holds for two memcpys.
                int getPos = (int)(_drained % capacity);
                int getFirst = Math.Min(n, capacity - getPos);
                Array.Copy(_ring, getPos, buffer, 0, getFirst);
                if (getFirst < n)
                {
                    Array.Copy(_ring, 0, buffer, getFirst, n - getFirst);
                }
                _drained += n;
                _emitted += n;
                AdvanceWire(_drained);   // R282ac: same law as Generate
                return n;
            }
        }

        /// <summary>Total samples discarded via M3 channel-aligned skip
        /// (distinct from asymmetric single-channel overflow drops).</summary>
        public long SynchronizedSkippedSamples
        {
            get { lock (_gate) { return _synchronizedSkippedSamples; } }
        }

        /// <summary>Advance this source's consume pointer to the first retained
        /// sample at or after <paramref name="targetWireIndex"/> without touching
        /// asymmetric overflow counters. Returns the number of local buffered
        /// samples skipped.</summary>
        public long SkipBeforeWireIndex(long targetWireIndex)
        {
            if (targetWireIndex < 0) return 0;
            lock (_gate)
            {
                if (_disposed || !_emitWireArmed) return 0;
                long buffered = _appended - _drained;
                if (buffered <= 0 || _emitWire >= targetWireIndex) return 0;
                long curLocal = _drained;
                long curWire = _emitWire;
                long stopLocal = curLocal;
                bool found = false;
                if (_segLocal.Count > 0)
                {
                    var el = _segLocal.GetEnumerator();
                    var ew = _segWire.GetEnumerator();
                    while (el.MoveNext() && ew.MoveNext())
                    {
                        long bLocal = el.Current;
                        long bWire = ew.Current;
                        if (bLocal > _appended) break;
                        if (bLocal > curLocal)
                        {
                            long span = bLocal - curLocal;
                            if (targetWireIndex - curWire <= span)
                            {
                                stopLocal = curLocal + Math.Max(0L, targetWireIndex - curWire);
                                found = true;
                                break;
                            }
                            curLocal = bLocal;
                            curWire = bWire;
                        }
                        else if (bWire > curWire)
                        {
                            curWire = bWire;
                        }
                        if (curWire >= targetWireIndex)
                        {
                            stopLocal = curLocal;
                            found = true;
                            break;
                        }
                    }
                }
                if (!found && curLocal < _appended)
                {
                    long rem = _appended - curLocal;
                    long take = Math.Min(rem, Math.Max(0L, targetWireIndex - curWire));
                    stopLocal = curLocal + take;
                }
                long skip = stopLocal - _drained;
                if (skip <= 0) return 0;
                _drained = stopLocal;
                _synchronizedSkippedSamples += skip;
                AdvanceWire(_drained);
                return skip;
            }
        }

        /// <summary>R282ac (the segment ledger): the TRUE device index of the
        /// next sample the emit side will hand out — holes included. The
        /// rolling mirror feed reads it after each chunk and lands the chunk
        /// at its own true x (TryGetWireStart's law); the sewn counters
        /// (emitted + overflowed + gapped) could only ever reconstruct a
        /// POSITION, never the chunk's own start when a hole sat inside what
        /// the consumer held. Unarmed (nothing consumed yet) it reads 0.</summary>
        public long EmitWireIndex
        {
            get { lock (_gate) { return _emitWireArmed ? _emitWire : 0; } }
        }

        /// <summary>R282ac: drain up to maxCount samples into the caller's
        /// buffer WITHOUT ever crossing a wire hole — the return is one
        /// contiguous WIRE segment, and wireStartIndex is its first sample's
        /// true device index. A short return with data still buffered means
        /// the segment ended at a hole (the next call starts the post-hole
        /// segment at its own true index); a short return with nothing
        /// buffered is the tap's momentary-dry, exactly like GenerateInto.
        /// The samples themselves are the same stream GenerateInto hands
        /// out — only the CHUNK BOUNDARIES tell the truth now.</summary>
        public int GenerateIntoSegments(double[] buffer, int maxCount,
            out long wireStartIndex)
        {
            wireStartIndex = 0;
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (maxCount < 0) throw new ArgumentOutOfRangeException("maxCount");
            if (maxCount > buffer.Length)
            {
                throw new ArgumentException(
                    "maxCount exceeds the buffer length.", "maxCount");
            }
            lock (_gate)
            {
                long buffered = _appended - _drained;
                if (buffered <= 0 || !_emitWireArmed) return 0;
                long cap = buffered;
                if (_segLocal.Count > 0)
                {
                    long b = _segLocal.Peek();
                    if (b > _drained && b - _drained < cap) cap = b - _drained;
                }
                int n = (int)Math.Min((long)maxCount, cap);
                if (n <= 0) return 0;
                EnsureEmissionFits(n);
                wireStartIndex = _emitWire;
                int capacity = _ring.Length;
                // R64 (S2-11): the drain twin's two-segment law (see
                // Generate) — the gate holds for two memcpys.
                int getPos = (int)(_drained % capacity);
                int getFirst = Math.Min(n, capacity - getPos);
                Array.Copy(_ring, getPos, buffer, 0, getFirst);
                if (getFirst < n)
                {
                    Array.Copy(_ring, 0, buffer, getFirst, n - getFirst);
                }
                _drained += n;
                _emitted += n;
                AdvanceWire(_drained);
                return n;
            }
        }

        public object WireClockIdentity
        {
            get
            {
                var domains = _device as IDeviceChannelClockDomains;
                // Same device object is NOT evidence of a shared ADC timer.
                // An unknown device can still capture one channel, but no
                // pair may claim a physical common clock without a provider.
                return domains != null ? domains.ClockIdentityForChannel(_channelId) : null;
            }
        }
        public long WireEpoch { get { lock (_gate) { return _wireEpoch; } } }
        public long NextWireIndex { get { return EmitWireIndex; } }
        public bool WireIndexVerified
        {
            get { lock (_gate) { return !_disposed && _invalidIndexFrames == 0
                && !_gapCountSaturated && !_gapSamplesSaturated && !_invalidIndexCountersSaturated
                && _estimatedIndexFrames == 0 && !_estimatedIndexFramesSaturated
                && _invalidRateMetadataFrames == 0 && _observedRateChanges == 0; } }
        }

        /// <summary>R115 approximate trigger (Rev V 3 MS/s): the 1 us timestamp vs 0.33 us period makes
        /// every run estimated — refusing would blank trigger forever. AllowApproximateTrigger permits
        /// ONLY estimated-index faults to be considered verified for trigger capture; rate changes,
        /// gaps, invalid indices still refuse. This property is the approximate view.</summary>
        public bool WireIndexApproximatelyVerified
        {
            get
            {
                lock (_gate)
                {
                    if (WireIndexVerified) return true;
                    if (_disposed) return false;
                    if (_invalidIndexFrames != 0 || _invalidIndexCountersSaturated) return false;
                    if (_gapCountSaturated || _gapSamplesSaturated) return false;
                    if (_invalidRateMetadataFrames != 0 || _observedRateChanges != 0) return false;
                    // Remaining fault that can make WireIndexVerified false is estimated index.
                    // Any estimated fault (including planar ingress estimated) is the approximate case.
                    if (_estimatedIndexFrames != 0 || _estimatedIndexFramesSaturated || PlanarIngressIncomplete) return true;
                    return false;
                }
            }
        }

        public double[] GenerateWireSegment(int count, out long wireStartIndex)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            wireStartIndex = 0;
            if (count == 0) return new double[0];
            // The trigger pulls 4096-code rounds; unlike Generate this
            // atomic read never crosses a ledger boundary.
            var buffer = new double[count];
            int got = GenerateIntoSegments(buffer, count, out wireStartIndex);
            if (got == 0) return new double[0];
            if (got != count) Array.Resize(ref buffer, got);
            return buffer;
        }

        // Caller holds _gate. Refuse before copying or moving the read
        // pointer, so an unrepresentable emitted count cannot wrap or
        // silently consume the still-buffered samples.
        private void EnsureEmissionFits(int count)
        {
            if (_emitted > long.MaxValue - count)
                throw new InvalidOperationException("Stream emission counter exhausted; buffered samples remain undrained.");
        }

        /// <summary>R282ac: advance the wire accounting to a local index —
        /// called by every path that moves the read pointer (emits, the
        /// overflow drops, Reset). Boundaries at or below the target pop and
        /// JUMP the wire index across their hole; between boundaries the wire
        /// advances one per sample. Caller holds _gate.</summary>
        private void AdvanceWire(long toLocal)
        {
            if (!_emitWireArmed) return;
            while (_segLocal.Count > 0 && _segLocal.Peek() <= toLocal)
            {
                long bLocal = _segLocal.Dequeue();
                long bWire = _segWire.Dequeue();
                _emitWire += bLocal - _wireCursorLocal;   // the pre-boundary span
                _emitWire = bWire;                        // the hole jumps here
                _wireCursorLocal = bLocal;
            }
            _emitWire += toLocal - _wireCursorLocal;
            _wireCursorLocal = toLocal;
        }

        /// <summary>Documented stream semantics: discards whatever arrived
        /// but was not yet consumed, and zeroes the emission counter. The
        /// run-cumulative honesty counters (gaps / overflows / duplicates
        /// rate/index metadata anomalies and saturation flags) are KEPT —
        /// a reset must never launder losses. The device itself
        /// is untouched.</summary>
        public void Reset()
        {
            lock (_gate)
            {
                if (_wireEpoch == long.MaxValue)
                    throw new InvalidOperationException("Device wire epoch counter exhausted.");
                _drained = _appended;
                _emitted = 0;
                // R282ac: the pending ledger dies with the pending data — the
                // honesty counters above still stand (a reset never launders
                // losses); the next append re-arms the base at its own truth.
                _segLocal.Clear();
                _segWire.Clear();
                _emitWireArmed = false;
                // R110 (S2-06): the EXPECTATION dies with the discarded
                // data. The old Reset kept _nextIndex/_sawIndex, so a
                // device that restarted its stream from index 0 after a
                // Reset (a replay re-run on the same source, a board
                // reset mid-session) hit the duplicate law for EVERY
                // frame — the whole stream skipped as retransmits,
                // counted but never shown. The next frame arms at ITS
                // OWN truth; the honesty counters above stay (a reset
                // never launders losses — the R282ac law rides).
                _nextIndex = 0;
                _sawIndex = false;
                _wireEpoch++;
                _hasFrameRate = false;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                // R20 (V2 S5-01): a waiter parked in WaitForData leaves
                // NOW, not at its slice timeout — its next Generate is dry
                // and its own cancel loop does the rest.
                Monitor.PulseAll(_gate);
            }
            if (_planarSession == null) _device.DataAvailable -= OnFrame;
            else _planarSession.CalibratedDataAvailable -= OnFrame;
        }
    }
}
