// =====================================================================
// ENF OcsFFT — App / Services / ScopeTapHub.cs
// ---------------------------------------------------------------------------
// R257 (the live FFT/STFT law, ENF's ruling: «بخش‌های fft and stft رو هم از
// حالت تست بیار بیرون و ببرشون روی داده‌های واقعی»): the oscilloscope owns
// the device session (the board carries ONE session — a second window must
// never open its own), so the analyzer windows tap the SCOPE's live stream
// through this hub — the SerialTapHub pattern (the console feeds, the
// dashboard taps; here the scope feeds, the FFT/STFT windows tap).
//
// Contract (documented, honest):
//   * the scope feeds ONLY when a window holds a Tap (HasSubscribers) —
//     with no takers the hot path pays one volatile bool read, nothing
//     else (the R251c zero-alloc drain law is untouched);
//   * one RING per channel (524288 samples = 4 MB): the feed is a memcpy
//     under a short lock, the read is a memcpy under the same lock — no
//     per-sample work, no allocation on either side (the reader reuses
//     its buffer);
//   * the run HEADER (rate, channel count, mode) is an immutable class
//     swapped by reference — a reader either sees the old run or the new
//     one, never a torn pair. RunStarted clears the rings (a new run is a
//     new signal); RunStopped keeps them (the last block stays analyzable
//     after Stop — the bench habit);
//   * MODE TRUTH: in ROLLING the feed is the channel-processed ACQUIRED
//     stream (post coupling/probe/acquisition-mode — what the scope's own
//     measurements see); in TRIGGERED the feed is the CAPTURED WINDOWS —
//     which since R260 pass the channel front end IN-PLACE at capture time
//     (BUG-020 closed), so both regimes carry the same coupled volts —
//     the header's Mode says which regime the data came from, and the
//     analyzer windows show it. Never a silent mismatch.
// =====================================================================

using System;
using System.Globalization;   // GPT-F15: the lock-evidence line is culture-stable
using Enf.OcsFFT.Core;   // GPT-F15: LockMeter/Log/LockMeterReport (the lock instrument)
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>One channel's live ring: what the scope acquired, newest last.</summary>
    public sealed class ScopeTapChannel
    {
        /// <summary>524288 samples (4 MB) per channel — the FFT's largest
        /// block is 2^18, and the ring must hold it plus the arrival during
        /// one analysis.</summary>
        public const int RingCapacity = 1 << 19;

        private readonly object _gate = new object();
        private readonly ScopeAcquisition.DeepRing _ring = new ScopeAcquisition.DeepRing(RingCapacity);
        private long _written;     // total samples fed this run (the absolute clock)

        // MSO-only view of the ring. These stamps describe the hub header
        // observed at feed time, not the physical source's clock or identity.
        // Other readers keep their existing ring/cursor behavior.
        private long _msoRingRunId;
        private long _msoEpochStart;
        private long _msoLastSubscriptionEpoch;
        private ScopeTapRunHeader _msoLastFeedHeader;
        private object _msoLastWindowId;
        // A channel-local mutation stamp, protected by _gate. It covers data,
        // gaps, clears and metadata-only invalidation, including empty rings.
        // Never reset it on a run change. This is not a hardware timestamp.
        private long _msoSnapshotVersion;
        // Separate channel-local population epoch: advances only for an
        // observed run, gap, subscription, metadata or front-end boundary,
        // not for ordinary feeds. It is not proof that no loss occurred.
        private long _measurementEpochVersion;

        /// <summary>Total samples fed since the run started (the reader's cursor base).</summary>
        public long Written
        {
            get { lock (_gate) { return _written; } }
        }

        /// <summary>Position and observed population epoch, captured under the
        /// same channel lock. The epoch records software-observed boundaries,
        /// not proof of device-level continuity.</summary>
        internal void GetMeasurementCursor(out long written, out long epoch)
        {
            lock (_gate) { written = _written; epoch = _measurementEpochVersion; }
        }

        internal bool IsMeasurementEpochCurrent(long epoch)
        {
            lock (_gate) { return _measurementEpochVersion == epoch; }
        }

        // The observed-feed API carries a snapshot captured around the
        // actual Process call; compatibility feeds still sample at feed
        // time and do not prove that timing. Null means no trusted label,
        // including before the first feed or across an overlapping edit.
        // A later Configure cannot rewrite a snapshot. RunStarted clears it with the rings
        // (a new run is a new signal — its feeds re-name the state);
        // RunStopped deliberately KEEPS it (the last block stays
        // analyzable after Stop, and its provenance must survive with
        // it).
        private volatile ChannelFrontEndState _frontEnd;

        // GPT-F15 (the report's tap-lock item, STAGE 1 — MEASUREMENT
        // FIRST): the report's own staged solution demands the instrument
        // BEFORE any redesign — "lock hold time p50/p95/p99/max for
        // CopyIn, SnapshotLatest, ReadNew, correlated with
        // overflowDropped, GapCount, pull latency". THE CORRELATIONS, on
        // this channel's own numbers: the producer's WAIT meter is the
        // pull-latency correlation (the drain blocks on this gate exactly
        // as long as a reader holds it — a 2 MiB SnapshotLatest is
        // hundreds of microseconds of hold); the reader-lag accumulator
        // (_lagSamplesTotal, the summed skippedFromOldest) is the
        // overflow correlation — the samples the ring wrapped past an
        // unread cursor, the tap's own overflowDropped; GapSeq is the
        // hole count. All meters record under this channel's gate (the
        // only writer — a meter that took its own lock would measure
        // itself); RunStarted resets them with the rings; RunStopped
        // LOGS them (one line per fed channel) — the bench's acceptance
        // readout (Fs=1MS/s, FFT N=262144, STFT live). THE HONEST SCOPE:
        // this is measurement, not a redesign — sequence-stamped slots
        // and per-subscriber cursors are justified only by numbers this
        // instrument produces on a real bench.
        private readonly Enf.OcsFFT.Core.LockMeter _copyInHold = new Enf.OcsFFT.Core.LockMeter();
        private readonly Enf.OcsFFT.Core.LockMeter _copyInWait = new Enf.OcsFFT.Core.LockMeter();
        private readonly Enf.OcsFFT.Core.LockMeter _readNewHold = new Enf.OcsFFT.Core.LockMeter();
        private readonly Enf.OcsFFT.Core.LockMeter _snapshotHold = new Enf.OcsFFT.Core.LockMeter();
        private long _lagSamplesTotal;   // GPT-F15: the summed wrap-skips (the reader-lag/overflow correlation)

        /// <summary>GPT-F14: the latest front-end label (null before the
        /// first feed or when its observation was unverified). The analyzers'
        /// source label reads this — the RAW/pre-coupling phrase may
        /// only be displayed when Applied is false.</summary>
        public ChannelFrontEndState FrontEnd
        {
            get { return _frontEnd; }
        }

        /// <summary>The oldest sample position still retained (the wrap frontier).</summary>

        internal void Clear(long runId)
        {
            lock (_gate)
            {
                unchecked { _msoSnapshotVersion++; }
                ScopeTapHub.AdvanceMsoBoundaryEpoch();
                unchecked { _measurementEpochVersion++; }
                _ring.RemoveHead(int.MaxValue);
                _written = 0;
                _msoRingRunId = runId;
                _msoEpochStart = 0;
                _metadataBoundary = 0;
                _msoLastSubscriptionEpoch = 0;
                _msoLastFeedHeader = null;
                _msoLastWindowId = null;
                _frontEnd = null;   // clear the label in the same gate as its data
                _wireGaps.Clear();   // P1-4: a new run is a new signal — the old run's holes are stale
                _copyInHold.Reset();   // GPT-F15: ...and a new measurement (the old run's lock evidence
                _copyInWait.Reset();   // reset with the next run; a busy stop may report them unavailable)
                _readNewHold.Reset();
                _snapshotHold.Reset();
                _lagSamplesTotal = 0;
                // R63 (S3-08): the window dies with its run too — the old
                // Clear left _lastChunkLength at the previous run's value,
                // and the FFT analyzer sized its one-window analysis on the
                // OLD run until the new run's first feed.
                _lastChunkLength = 0;
            }
        }

        /// <summary>Feed one acquired chunk (a memcpy under the lock; the
        /// scope calls this only when a tap is held).</summary>
        private int _lastChunkLength;   // R270: the newest feed's length (the triggered WINDOW size)

        /// <summary>R270: the newest chunk's length — in triggered mode
        /// the scope feeds one WINDOW per capture, so this is the window
        /// size. The FFT analyzer uses it to analyse ONE window instead
        /// of stitching across capture boundaries (a stitched spectrum
        /// is a fabricated signal).</summary>
        public int LastChunkLength
        {
            get { return Volatile.Read(ref _lastChunkLength); }
        }

        // ---- P1-4 (the audit's wire-hole item): the tap's own hole
        // metadata. The ring's continuity HIDES a wire hole: the scope's
        // staging ledger knows the device jumped (the mirror opens an
        // epoch on the same jump, the render shows an honest absent
        // pair), but the ring just appends the post-gap chunk behind the
        // pre-gap tail — an FFT block or an STFT frame SEWED across the
        // device's lost samples (splatter and spurs, the report's P-E
        // family). THE LAW: metadata only, never a parallel data path —
        // the scope NAMES the hole (NoteGap) before the post-gap chunk
        // is fed; the readers consult the marks (SnapshotLatest caps at
        // the post-gap tail; the STFT read stops at the boundary and
        // hands the hole to the streamer's Gap — blank rows, the axis
        // honest). The marks die when the ring wraps past them (the
        // wrap-skip's own Gap subsumes them then). Proven in
        /// tools/mirrors/mirror_p14.py (the sew reproduced on the old
        /// law, the new law green, the no-hole regression bit-identical).
        private sealed class WireGapMark
        {
            public long FedAt;      // the fed position where the post-gap data begins
            public long Missing;    // the hole's size, in output-grid samples
        }
        private readonly System.Collections.Generic.List<WireGapMark> _wireGaps =
            new System.Collections.Generic.List<WireGapMark>();
        private long _wireGapSeq;   // the holes ever noted (monotonic — the FFT hint's once-per-hole dedup)

        /// <summary>P1-4: the scope names a wire hole on this channel —
        /// called BEFORE the post-gap chunk is fed (the mark lands at
        /// the ring's write frontier, the readers' boundary).
        /// Back-to-back holes merge: there is no data between them to
        /// save.</summary>
        public void NoteGap(long missingSamples)
        {
            NoteGapStamped(missingSamples, null);
        }

        internal bool NoteGapStamped(long missingSamples, ScopeTapRunHeader expected)
        {
            if (missingSamples <= 0) return false;
            lock (_gate)
            {
                if (expected != null && (expected.RunId != _msoRingRunId
                    || !ScopeTapHub.IsFeedStillActive(expected))) return false;
                unchecked { _msoSnapshotVersion++; }
                ScopeTapHub.AdvanceMsoBoundaryEpoch();
                unchecked { _measurementEpochVersion++; }
                _wireGapSeq++;
                if (_wireGaps.Count > 0 && _wireGaps[_wireGaps.Count - 1].FedAt == _written)
                {
                    _wireGaps[_wireGaps.Count - 1].Missing += missingSamples;
                }
                else
                {
                    WireGapMark mark = new WireGapMark();
                    mark.FedAt = _written;
                    mark.Missing = missingSamples;
                    _wireGaps.Add(mark);
                }
                PruneWireGapsLocked();
                return true;
            }
        }

        /// <summary>The holes ever noted on this channel (monotonic —
        /// the FFT hint's once-per-hole dedup).</summary>
        public long GapSeq
        {
            get { lock (_gate) { return _wireGapSeq; } }
        }

        /// <summary>The newest retained wire hole's size in output-grid
        /// samples (0 when none) — the honest number for the trimmed
        /// live block.</summary>
        public long LastWireGapSamples
        {
            get { lock (_gate) { return _wireGaps.Count > 0 ? _wireGaps[_wireGaps.Count - 1].Missing : 0; } }
        }

        private void PruneWireGapsLocked()
        {
            long held = _written < RingCapacity ? _written : RingCapacity;
            long oldest = _written - held;
            // a mark whose post-gap data has fully wrapped away dies —
            // the wrap-skip's one big Gap subsumes it (the reader's
            // clamp lands at or past it). A mark exactly AT the oldest
            // retained sample stays: the skip covers it too (the
            // watermark rises to the clamp), but it must not vanish
            // while its boundary is still the retention edge.
            while (_wireGaps.Count > 0 && _wireGaps[0].FedAt < oldest)
            {
                _wireGaps.RemoveAt(0);
            }
        }

        public void CopyIn(double[] chunk)
        {
            // Direct callers have not named a hub header. Existing readers
            // may still use their data, but MSO must not ascribe it to one.
            CopyInStamped(chunk, null, null, null);
        }

        /// <summary>R669 (B9): feeds refused because the run that owned
        /// them had already been retired — the late packet. STOP is not
        /// a moment, it is a race: the device thread can be inside a
        /// read when the UI thread retires the run, and the chunk it is
        /// holding belongs to a run that no longer exists. Dropping it
        /// is correct. Dropping it SILENTLY is what this counter ends:
        /// a teardown that leaks shows up here as a number instead of as
        /// a stale trace nobody can explain.</summary>
        public long LateFeedsRefused
        {
            get { lock (_gate) { return _lateFeedsRefused; } }
        }

        /// <summary>R669 (B9): samples carried by those refused feeds —
        /// the size of the tail that STOP cut off.</summary>
        public long LateFeedSamplesRefused
        {
            get { lock (_gate) { return _lateFeedSamplesRefused; } }
        }

        private long _lateFeedsRefused;
        private long _lateFeedSamplesRefused;

        private static bool SameMsoIdentity(ScopeTapRunHeader left, ScopeTapRunHeader right)
        {
            return left != null && right != null
                && object.ReferenceEquals(left.MsoFeedEpoch, right.MsoFeedEpoch)
                && left.RunId == right.RunId
                && left.SampleRateHz == right.SampleRateHz
                && left.ResolutionBits == right.ResolutionBits
                && string.Equals(left.Mode, right.Mode, StringComparison.Ordinal)
                && string.Equals(left.Provenance.Signature, right.Provenance.Signature, StringComparison.Ordinal);
        }

        // Compare immutable observed snapshots, not mutable ScopeChannel
        // instances. The scope's observed-feed call sites bind them to
        // processing; the API relies on callers to supply that observation.
        // Compatibility feeds still observe only when they publish.
        private static bool SameObservedFrontEnd(ChannelFrontEndState left, ChannelFrontEndState right)
        {
            if (object.ReferenceEquals(left, right)) return true;
            return left != null && right != null
                && left.Applied == right.Applied && left.Coupling == right.Coupling
                && left.Probe == right.Probe && left.Scale == right.Scale && left.Offset == right.Offset
                && left.ProcessingSampleRateHz == right.ProcessingSampleRateHz
                && left.BwLimit == right.BwLimit && left.Invert == right.Invert
                && left.Calibrated == right.Calibrated
                && string.Equals(left.CalibrationSummary, right.CalibrationSummary, StringComparison.Ordinal)
                && string.Equals(left.Summary, right.Summary, StringComparison.Ordinal);
        }

        internal bool CopyInStamped(double[] chunk, ScopeTapRunHeader header,
            ChannelFrontEndState frontEnd, object windowId, long? observedSubscriptionEpoch = null)
        {
            if (chunk == null || chunk.Length == 0) return false;
            long waitStart = System.Diagnostics.Stopwatch.GetTimestamp();   // GPT-F15: the pull-latency clock
            lock (_gate)
            {
                long entered = System.Diagnostics.Stopwatch.GetTimestamp();
                _copyInWait.Record(entered - waitStart);   // GPT-F15: how long the producer WAITED (a reader's hold, from the other side)
                // RunStarted stamps each cleared ring before publishing its
                // new header. A feed carrying the old header must not land
                // in that freshly cleared ring during the transition.
                // R669 (B9): the guard used to begin "header != null",
                // so the one path that cannot prove which run it belongs
                // to — CopyIn(double[]), the unstamped compatibility
                // feed — was the one path that was never checked. A late
                // chunk arriving through it after STOP was appended to
                // the ring of whatever run came next. An unidentified
                // feed is not a trusted feed; it is refused once the hub
                // has a run identity to compare against at all.
                if (header == null)
                {
                    if (_msoRingRunId != 0 && !ScopeTapHub.AnyFeedActive())
                    {
                        _lateFeedsRefused++;
                        _lateFeedSamplesRefused += chunk.Length;
                        return false;
                    }
                }
                else if (header.RunId != _msoRingRunId
                    || !ScopeTapHub.IsFeedStillActive(header))
                {
                    _lateFeedsRefused++;
                    _lateFeedSamplesRefused += chunk.Length;
                    return false;
                }
                // A 0->1 subscriber transition can follow an arbitrarily
                // long period without tap feeds. The new subscriber needs
                // its own MSO epoch; legacy readers still retain the ring.
                long subscriptionEpoch = observedSubscriptionEpoch.HasValue
                    ? observedSubscriptionEpoch.Value : ScopeTapHub.MsoSubscriptionEpoch;
                // Advance before the first mutation, so even an exceptional
                // partial write cannot retain a previously validated stamp.
                unchecked { _msoSnapshotVersion++; }
                if (_msoLastSubscriptionEpoch != subscriptionEpoch
                    || !SameMsoIdentity(_msoLastFeedHeader, header)
                    || !SameObservedFrontEnd(_frontEnd, frontEnd))
                {
                    // Rare metadata/epoch changes must not be hidden by a
                    // second optimistic attempt. Ordinary same-state feeds
                    // do not touch this shared counter.
                    ScopeTapHub.AdvanceMsoBoundaryEpoch();
                    unchecked { _measurementEpochVersion++; }
                    _msoEpochStart = _written;
                }
                // A triggered acquisition is a new window even if its
                // front-end and subscription did not change. Invalidate
                // FFTs computed from the previous window without changing
                // the rolling measurement epoch's sample boundary.
                if (!object.ReferenceEquals(_msoLastWindowId, windowId))
                    unchecked { _measurementEpochVersion++; }
                _msoLastSubscriptionEpoch = subscriptionEpoch;
                _msoLastFeedHeader = header;
                _msoLastWindowId = windowId;
                _ring.AddRange(chunk);
                _written += chunk.Length;
                _frontEnd = frontEnd;   // data and observed label publish under the same gate
                _lastChunkLength = chunk.Length;
                if (_wireGaps.Count > 0) PruneWireGapsLocked();
                _copyInHold.Record(System.Diagnostics.Stopwatch.GetTimestamp() - entered);   // GPT-F15: the memcpy under the gate
                return true;
            }
        }

        // A non-empty front-end input can yield zero acquired samples
        // (e.g. an odd HighRes slice). If its observation was unverified,
        // retire the old MSO tail even though no ring sample was appended.
        // This is metadata uncertainty, not a wire-gap event.
        internal bool MarkFrontEndUnverifiedStamped(ScopeTapRunHeader header, long observedSubscriptionEpoch)
        {
            lock (_gate)
            {
                if (header == null || header.RunId != _msoRingRunId
                    || !ScopeTapHub.IsFeedStillActive(header)
                    || !SameMsoIdentity(header, ScopeTapHub.Current)
                    || observedSubscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch) return false;
                unchecked { _msoSnapshotVersion++; }
                ScopeTapHub.AdvanceMsoBoundaryEpoch();
                unchecked { _measurementEpochVersion++; }
                _msoEpochStart = _written;
                // Keep the captured epoch, even if a new subscriber arrives
                // after the check: a retired marker must never relabel itself.
                _msoLastSubscriptionEpoch = observedSubscriptionEpoch;
                _msoLastFeedHeader = header;
                _msoLastWindowId = null;
                _frontEnd = null;
                return true;
            }
        }

        /// <summary>P1-4 (the audit's wire-hole item) + E-2's skip law,
        /// ONE read: the samples NEW since absolute position `from`,
        /// read as ONE contiguous run — capped at the first UNCONSUMED
        /// wire hole. The reader's `gapsFedUpTo` watermark names the
        /// holes it already handed to its streamer's Gap (the rebuild
        /// and every cursor jump raise it). Returns the count copied
        /// into dest[0..n); the caller advances its cursor by
        /// `skippedFromOldest + n` (the E-2 loop advanced by n alone —
        /// the wrapped oldest block re-fed forever). When the run ends
        /// exactly at a hole's boundary — or the cursor sits on an
        /// unconsumed hole — `gapMissing` names it and `gapAt` is its
        /// fed position: the caller feeds the data it got, hands
        /// gapMissing to its streamer's Gap, and raises its watermark
        /// to `gapAt` (the cursor does NOT move: a hole occupies no fed
        /// samples). `skippedFromOldest` is the wrap: the samples (and
        /// holes) the ring no longer holds — one big Gap covers
        /// everything below the clamp, so the watermark rises with it.</summary>
        public int ReadNew(long from, long gapsFedUpTo, double[] dest,
            out long skippedFromOldest, out long gapAt, out long gapMissing)
        {
            gapAt = 0;
            gapMissing = 0;
            skippedFromOldest = 0;
            if (dest == null || dest.Length == 0) return 0;
            long waitStart = System.Diagnostics.Stopwatch.GetTimestamp();   // GPT-F15: the reader-side clock
            lock (_gate)
            {
                long entered = System.Diagnostics.Stopwatch.GetTimestamp();
                int read = ReadNewLocked(from, gapsFedUpTo, dest,
                    ref skippedFromOldest, ref gapAt, ref gapMissing);
                _lagSamplesTotal += skippedFromOldest;   // GPT-F15: the overflow correlation — the samples the ring wrapped past this cursor
                _readNewHold.Record(System.Diagnostics.Stopwatch.GetTimestamp() - entered);   // GPT-F15: the cursor read's hold
                return read;
            }
        }

        private int ReadNewLocked(long from, long gapsFedUpTo, double[] dest,
            ref long skippedFromOldest, ref long gapAt, ref long gapMissing)
        {
                long held = _written < RingCapacity ? _written : RingCapacity;
                long oldest = _written - held;
                skippedFromOldest = from < oldest ? oldest - from : 0;
                if (from < oldest) from = oldest;
                // the first UNCONSUMED hole: past the watermark — and
                // past the clamp when the wrap fired (the skip's one big
                // Gap subsumes every hole at or below the oldest
                // retained sample; a mark exactly AT the frontier still
                // fires: the reader parked there has pre-gap samples
                // staged — the sew this round exists to kill).
                long thresh = gapsFedUpTo;
                if (skippedFromOldest > 0 && oldest > thresh) thresh = oldest;
                int gi = -1;
                for (int i = 0; i < _wireGaps.Count; i++)
                {
                    if (_wireGaps[i].FedAt > thresh) { gi = i; break; }
                }
                // the belt: an unconsumed hole the cursor already passed
                // (the invariant says never — every jump raises the
                // watermark — the belt still names it BEFORE any data:
                // a sew must not compound)
                if (gi >= 0 && _wireGaps[gi].FedAt < from)
                {
                    gapAt = _wireGaps[gi].FedAt;
                    gapMissing = _wireGaps[gi].Missing;
                    return 0;
                }
                long available = _written - from;
                if (available <= 0 || (gi >= 0 && _wireGaps[gi].FedAt <= from))
                {
                    // nothing new to read — but a hole AT the cursor
                    // still reports (the parked-reader case)
                    if (gi >= 0 && _wireGaps[gi].FedAt == from)
                    {
                        gapAt = from;
                        gapMissing = _wireGaps[gi].Missing;
                    }
                    return 0;
                }
                long want = available < dest.Length ? available : dest.Length;
                if (gi >= 0 && from + want > _wireGaps[gi].FedAt)
                {
                    want = _wireGaps[gi].FedAt - from;
                }
                if (gi >= 0 && from + want == _wireGaps[gi].FedAt)
                {
                    gapAt = _wireGaps[gi].FedAt;
                    gapMissing = _wireGaps[gi].Missing;
                }
                if (want <= 0) return 0;
                int skipTail = (int)(available - want);
                return _ring.CopyTail(dest, skipTail, (int)want);
        }

        /// <summary>Copy the NEWEST min(count, held) samples into dest.
        /// Returns the count copied (0 when the ring is empty). The live
        /// FFT's per-refresh block — a spectrum analyzer re-analyzes the
        /// newest window every refresh, overlapping is its nature.
        /// P1-4: the block is the newest CONTIGUOUS run — a retained
        /// wire hole caps the take at the post-gap tail (the length
        /// since the LAST gap; every older hole sits before it by
        /// construction). A block spanning the hole would be a
        /// fabricated signal — the R270 stitching law, wire-side.</summary>
        public int SnapshotLatest(double[] dest)
        {
            if (dest == null || dest.Length == 0) return 0;
            long waitStart = System.Diagnostics.Stopwatch.GetTimestamp();   // GPT-F15: the big-copy clock (a 2 MiB take holds the gate)
            lock (_gate)
            {
                long entered = System.Diagnostics.Stopwatch.GetTimestamp();
                int taken = SnapshotLatestLocked(dest);
                _snapshotHold.Record(System.Diagnostics.Stopwatch.GetTimestamp() - entered);   // GPT-F15: the snapshot's hold — the report's headline number
                return taken;
            }
        }

        /// <summary>Copy a Measurement Suite window and its software feed
        /// position as one channel-locked snapshot. Reuse the same header,
        /// subscription and frontend epoch guards as MSO, including latest
        /// triggered-window and gap boundaries. A hub position is not a
        /// physical timestamp or proof of acquisition continuity.</summary>
        public int SnapshotLatestForMeasurement(double[] dest, ScopeTapRunHeader expected,
            out long endWritten)
        {
            object ignoredWindow;
            long ignoredVersion;
            return SnapshotLatestForMeasurement(dest, expected, out endWritten, out ignoredWindow, out ignoredVersion);
        }

        /// <summary>Also return the logical trigger-window key and channel
        /// mutation stamp for a conservative dual-channel comparison.</summary>
        public int SnapshotLatestForMeasurement(double[] dest, ScopeTapRunHeader expected,
            out long endWritten, out object windowId, out long snapshotVersion)
        {
            long ignoredEpoch;
            return SnapshotLatestForMeasurement(dest, expected, out endWritten, out windowId,
                out snapshotVersion, out ignoredEpoch);
        }

        /// <summary>Also return a channel-local observed population epoch in
        /// the same locked copy as the samples. Ordinary feeds do not change
        /// it; noted gaps and observed metadata/front-end boundaries do. This
        /// software token cannot establish physical continuity.</summary>
        public int SnapshotLatestForMeasurement(double[] dest, ScopeTapRunHeader expected,
            out long endWritten, out object windowId, out long snapshotVersion, out long measurementEpoch)
        {
            bool mismatch;
            int taken = SnapshotLatestForMso(dest, expected, out endWritten, out mismatch, out windowId,
                out snapshotVersion, out measurementEpoch);
            return mismatch ? 0 : taken;
        }

        /// <summary>
        /// Copy an MSO tail together with its feed position under this
        /// channel's lock. Reject a different ring run or last feed header;
        /// never include samples from an older observed header or front-end
        /// epoch. Guarded feeds have a software producer lease; neither that
        /// lease nor the logical window key is a physical time anchor.
        /// </summary>
        public int SnapshotLatestForMso(double[] dest, ScopeTapRunHeader expected,
            out long endWritten, out bool identityMismatch)
        {
            object ignored;
            return SnapshotLatestForMso(dest, expected, out endWritten, out identityMismatch, out ignored);
        }

        /// <summary>Also returns the producer's logical triggered-window key;
        /// equality of keys is not evidence of a shared physical clock.</summary>
        public int SnapshotLatestForMso(double[] dest, ScopeTapRunHeader expected,
            out long endWritten, out bool identityMismatch, out object windowId)
        {
            long ignored;
            return SnapshotLatestForMso(dest, expected, out endWritten, out identityMismatch,
                out windowId, out ignored);
        }

        /// <summary>Copy one channel and capture its mutation stamp under the
        /// same lock. The stamp is meaningful only for post-validation against
        /// this channel; it does not identify a common physical capture.</summary>
        public int SnapshotLatestForMso(double[] dest, ScopeTapRunHeader expected,
            out long endWritten, out bool identityMismatch, out object windowId, out long snapshotVersion)
        {
            long ignoredEpoch;
            return SnapshotLatestForMso(dest, expected, out endWritten, out identityMismatch,
                out windowId, out snapshotVersion, out ignoredEpoch);
        }

        private int SnapshotLatestForMso(double[] dest, ScopeTapRunHeader expected,
            out long endWritten, out bool identityMismatch, out object windowId,
            out long snapshotVersion, out long measurementEpoch)
        {
            endWritten = 0;
            identityMismatch = false;
            windowId = null;
            snapshotVersion = 0;
            measurementEpoch = 0;
            if (dest == null || dest.Length == 0) return 0;
            lock (_gate)
            {
                long entered = System.Diagnostics.Stopwatch.GetTimestamp();
                snapshotVersion = _msoSnapshotVersion;
                measurementEpoch = _measurementEpochVersion;
                endWritten = _written;
                long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
                if (expected == null || _msoRingRunId != expected.RunId
                    || (_written > 0 && (_msoLastSubscriptionEpoch != subscriptionEpoch
                        || !SameMsoIdentity(_msoLastFeedHeader, expected))))
                {
                    identityMismatch = true;
                    return 0;
                }
                // A null label on an otherwise stamped feed means the
                // producer could not prove a stable front-end observation.
                // Keep the samples for legacy readers, but do not present
                // them to MSO as a coherent, labelled epoch.
                if (_written > 0 && _frontEnd == null)
                {
                    identityMismatch = true;
                    return 0;
                }
                bool triggered = string.Equals(expected.Mode, "triggered", StringComparison.Ordinal);
                if (_written > 0 && triggered && _msoLastWindowId == null)
                {
                    identityMismatch = true;   // a legacy feed cannot establish a shared window
                    return 0;
                }
                windowId = _msoLastWindowId;
                long minimumStart = _msoEpochStart;
                // Triggered feeds are distinct windows, not a continuous
                // recording. Only the latest feed may be offered to MSO;
                // never sew two trigger windows together into one trace.
                if (string.Equals(expected.Mode, "triggered", StringComparison.Ordinal)
                    && _written - _lastChunkLength > minimumStart)
                    minimumStart = _written - _lastChunkLength;
                int taken = SnapshotLatestLocked(dest, minimumStart);
                _snapshotHold.Record(System.Diagnostics.Stopwatch.GetTimestamp() - entered);
                // A first subscriber may have arrived while the copy was in
                // progress. Never return that in-flight old-epoch snapshot.
                if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
                {
                    identityMismatch = true;
                    windowId = null;
                    return 0;
                }
                return taken;
            }
        }

        /// <summary>Whether a channel is unchanged since its stamped copy.
        /// The caller also has to validate the shared header and subscriber
        /// epoch; those are not governed by this channel's lock.</summary>
        internal bool IsMsoSnapshotCurrent(long snapshotVersion)
        {
            lock (_gate) { return _msoSnapshotVersion == snapshotVersion; }
        }

        private long _metadataBoundary;

        internal void MarkMetadataBoundary()
        {
            lock (_gate)
            {
                _metadataBoundary = _written;
                unchecked { _measurementEpochVersion++; }
            }
        }

        private int SnapshotLatestLocked(double[] dest)
        {
            return SnapshotLatestLocked(dest, _metadataBoundary);
        }

        private int SnapshotLatestLocked(double[] dest, long minimumStart)
        {
                long held = _written < RingCapacity ? _written : RingCapacity;
                long cap = _written - held;   // the oldest retained — no marks: the whole ring is one run
                if (minimumStart > cap) cap = minimumStart;
                if (_wireGaps.Count > 0 && _wireGaps[_wireGaps.Count - 1].FedAt > cap)
                {
                    cap = _wireGaps[_wireGaps.Count - 1].FedAt;
                }
                long tail = _written - cap;
                long want = dest.Length < tail ? dest.Length : tail;
                if (want <= 0) return 0;
                return _ring.CopyTail(dest, 0, (int)want);
        }

        /// <summary>GPT-F15: the channel's lock-evidence reading — the
        /// three gated copies' hold p50/p95/p99/max, the producer's wait,
        /// the reader lag and the hole count, one immutable object. Call
        /// RARELY (the window sorts ride the gate for a few
        /// microseconds — nothing against the copies being measured,
        /// but a stats read is not a hot path).</summary>
        public ScopeTapLockReport LockReport()
        {
            lock (_gate) { return LockReportInsideGate(); }
        }

        private ScopeTapLockReport LockReportInsideGate()
        {
            return new ScopeTapLockReport(
                _copyInHold.Snapshot(), _copyInWait.Snapshot(),
                _readNewHold.Snapshot(), _snapshotHold.Snapshot(),
                _lagSamplesTotal, _wireGapSeq,
                _lateFeedsRefused, _lateFeedSamplesRefused);
        }

        // Stop must not wait for an FFT/STFT reader holding this gate.
        // A new run can clear a channel before its old report is captured;
        // never attribute the successor's counters to the stopped run.
        internal bool TryLockReportForRun(long runId, out ScopeTapLockReport report, out bool stale)
        {
            report = null;
            stale = false;
            if (!Monitor.TryEnter(_gate)) return false;
            try
            {
                if (_msoRingRunId != runId) { stale = true; return true; }
                report = LockReportInsideGate();
                return true;
            }
            finally { Monitor.Exit(_gate); }
        }
    }

    /// <summary>GPT-F15 (the report's tap-lock item, stage 1): one
    /// channel's tap-lock evidence — the instrument the report demanded
    /// BEFORE any ring redesign (hold p50/p95/p99/max for the three
    /// gated copies, the producer's wait = the pull-latency
    /// correlation, the reader lag = the overflow correlation, and the
    /// hole count). Immutable; built under the channel's gate.</summary>
    public sealed class ScopeTapLockReport
    {
        /// <summary>CopyIn's hold (the producer's memcpy under the gate).</summary>
        public readonly LockMeterReport CopyInHold;
        /// <summary>CopyIn's WAIT (the producer blocked on a reader's hold — the pull-latency correlation).</summary>
        public readonly LockMeterReport CopyInWait;
        /// <summary>ReadNew's hold (the STFT cursor read).</summary>
        public readonly LockMeterReport ReadNewHold;
        /// <summary>SnapshotLatest's hold (the FFT's big take — the report's headline suspect).</summary>
        public readonly LockMeterReport SnapshotHold;
        /// <summary>The summed wrap-skips (skippedFromOldest) — the samples the ring wrapped past unread cursors: the tap's own overflowDropped.</summary>
        public readonly long LagSamplesTotal;
        /// <summary>The wire holes ever noted on this channel (GapSeq).</summary>
        public readonly long GapsNoted;
        /// <summary>R669 (B9): feeds refused because their run had already
        /// been retired — the late packet, now a number instead of a
        /// silent return false.</summary>
        public readonly long LateFeedsRefused;
        /// <summary>R669 (B9): the samples those refused feeds carried.</summary>
        public readonly long LateFeedSamplesRefused;

        internal ScopeTapLockReport(LockMeterReport copyInHold, LockMeterReport copyInWait,
            LockMeterReport readNewHold, LockMeterReport snapshotHold,
            long lagSamplesTotal, long gapsNoted,
            long lateFeedsRefused, long lateFeedSamplesRefused)
        {
            LateFeedsRefused = lateFeedsRefused;
            LateFeedSamplesRefused = lateFeedSamplesRefused;
            CopyInHold = copyInHold;
            CopyInWait = copyInWait;
            ReadNewHold = readNewHold;
            SnapshotHold = snapshotHold;
            LagSamplesTotal = lagSamplesTotal;
            GapsNoted = gapsNoted;
        }

        /// <summary>The one-line bench form: every meter's n/p50/p95/p99/max
        /// plus the two correlation counters, culture-stable.</summary>
        public string Describe()
        {
            return "feeds " + CopyInHold.DescribeUs()
                + " · wait " + CopyInWait.DescribeUs()
                + " · reads " + ReadNewHold.DescribeUs()
                + " · snapshots " + SnapshotHold.DescribeUs()
                + " · lag " + LagSamplesTotal.ToString(CultureInfo.InvariantCulture)
                + " smp · gaps " + GapsNoted.ToString(CultureInfo.InvariantCulture)
                // R669 (B9): the late tail, printed only when it exists —
                // a zero here is the normal case and adding it to every
                // line would bury the one that is not zero.
                + (LateFeedsRefused > 0
                    ? (" · late feeds refused " + LateFeedsRefused.ToString(CultureInfo.InvariantCulture)
                        + " (" + LateFeedSamplesRefused.ToString(CultureInfo.InvariantCulture)
                        + " smp arrived after their run was retired)")
                    : "");
        }
    }

    /// <summary>An opaque software producer lease for one scope run. It is
    /// not a device timestamp, continuity proof or synchronization proof.</summary>
    public sealed class ScopeTapProducer
    {
        internal ScopeTapProducer() { }
    }

    /// <summary>The immutable run header — swapped by reference, never mutated.</summary>
    public sealed class ScopeTapRunHeader
    {
        public readonly long RunId;
        public readonly int Channels;
        public readonly double SampleRateHz;
        public readonly string Mode;      // "rolling" | "triggered"
        public readonly bool Running;
        /// <summary>R262 (ENF's ADC direction: «یواش‌یواش باید بریم سراغ
        /// کانفیگوریشن ADC … resolutionش رو تعیین بکنیم»): the run's ADC
        /// resolution in bits (6..16 on his board; 0 = unknown/unset). The
        /// analyzers read it for the ADC-aware numbers (the quantization
        /// floor, ENOB). The frequency math itself is resolution-independent
        /// — honestly stated, never silently faked.</summary>
        public readonly int ResolutionBits;
        /// <summary>GPT-F05: the producer's announced representation —
        /// the wire family's echoed configure, acquire mode, low-rate
        /// decimator, composite representation and eligibility signature.
        /// This software announcement is not proof of physical capture or
        /// an unchanged configuration throughout processing. Never null;
        /// the analyzers' one policy
        /// (SpectrumEligibility) reads it, and the F-04 session cursor
        /// retires its block on a signature change (a mask with
        /// incompatible bin meaning retires with it — the report's own
        /// acceptance).</summary>
        public readonly Enf.OcsFFT.Core.Signals.AcquisitionProvenance Provenance;
        /// <summary>LX-01: Per-channel display engineering units ("V", "A", ...).</summary>
        public readonly string[] Units;

        public string UnitOf(int channel)
        {
            if (Units != null && channel >= 0 && channel < Units.Length)
            {
                return Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(Units[channel]);
            }
            return "V";
        }

        // Internal MSO stamp changes on each meaningful metadata update,
        // even when an earlier value is later restored. It represents what
        // the hub observed, not a producer or hardware session identifier.
        internal readonly object MsoFeedEpoch;
        // Null only for the compatibility API's explicitly unguarded runs.
        internal readonly ScopeTapProducer Producer;

        internal ScopeTapRunHeader(long runId, int channels, double sampleRateHz,
            string mode, bool running, int resolutionBits,
            Enf.OcsFFT.Core.Signals.AcquisitionProvenance provenance, object msoFeedEpoch = null,
            ScopeTapProducer producer = null, string[] units = null)
        {
            RunId = runId;
            Channels = channels;
            SampleRateHz = sampleRateHz;
            Mode = mode ?? "";
            Running = running;
            ResolutionBits = resolutionBits;
            Provenance = provenance ?? Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default;
            MsoFeedEpoch = msoFeedEpoch ?? new object();
            Producer = producer;
            if (units != null && units.Length > 0)
            {
                var copy = new string[units.Length];
                for (int i = 0; i < units.Length; i++)
                {
                    copy[i] = Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(units[i]);
                }
                Units = copy;
            }
            else
            {
                Units = new[] { "V", "V", "V" };
            }
        }
    }

    /// <summary>The scope's live-stream hub. Scope remains the sole device
    /// owner/feeder; analyzers use ring Taps, while planar consumers get only
    /// independent read-only copied-block cursors.</summary>
    public static class ScopeTapHub
    {
        private static readonly ScopeTapChannel[] _channels = BuildChannels();

        // Only discarded/trimmed MSO scratch arrays may return here. Each
        // physical slot retains at most one exact-size buffer, up to 512 KiB;
        // this is not a bound on in-flight snapshots or total process RAM.
        internal const int MaxRetainedMsoScratchSamples = 65536;
        private static readonly double[][] _msoScratch = new double[ChannelCatalog.AnalogInputCount][];

        internal static double[] TryTakeMsoScratch(int channel, int samples)
        {
            if (samples > MaxRetainedMsoScratchSamples) return null;
            // Exchange gives one caller exclusive ownership, even when two
            // MSO windows or a UI/worker snapshot overlap. A different size
            // cannot be passed to SnapshotLatestForMso: it sets the depth.
            double[] buffer = Interlocked.Exchange(ref _msoScratch[channel], null);
            return buffer != null && buffer.Length == samples ? buffer : null;
        }

        internal static double[] RentMsoScratch(int channel, int samples)
        {
            return TryTakeMsoScratch(channel, samples) ?? new double[samples];
        }

        internal static void ReturnMsoScratch(int channel, double[] buffer)
        {
            if (buffer == null || buffer.Length > MaxRetainedMsoScratchSamples) return;
            // If another lease already returned, discard this one rather than
            // keeping an unbounded list or returning an array to two callers.
            Interlocked.CompareExchange(ref _msoScratch[channel], buffer, null);
        }

        private static ScopeTapChannel[] BuildChannels()
        {
            var rings = new ScopeTapChannel[ChannelCatalog.AnalogInputCount];
            for (int ch = 0; ch < rings.Length; ch++) rings[ch] = new ScopeTapChannel();
            return rings;
        }

        /// <summary>One ring per analog input channel.</summary>
        public static ScopeTapChannel[] Channels
        {
            get { return _channels; }
        }

        private static int _subscribers;
        private static int _generalSubscribers;
        private static int _fftSubscribers;
        private static int _stftSubscribers;
        private static readonly object _subscriberGate = new object();
        private static readonly object _planarFftGate = new object();
        private static PlanarFftTap _planarFftTap;
        private static long _planarFftRunId;
        private static bool _planarFftEligible;
        private static readonly object _planarStftGate = new object();
        private static PlanarStftTap _planarStftTap;
        private static long _planarStftRunId;
        private static bool _planarStftEligible;
        private static long _msoSubscriptionEpoch;
        private static long _msoBoundaryEpoch;

        // Changes on channel clears, noted wire gaps and observed feed-state
        // transitions. It only prevents an MSO live retry from hiding a
        // boundary; it neither detects unreported loss nor proves continuity.
        internal static long MsoBoundaryEpoch
        {
            get { return Interlocked.Read(ref _msoBoundaryEpoch); }
        }

        /// <summary>R654 (F4): THE RATE EPOCH — one monotone number every
        /// consumer can compare instead of comparing two doubles and
        /// hoping. A rate change is not "a different number in the
        /// header": it is a BOUNDARY, and samples either side of it have
        /// different time bases. Consumers that cache per-rate state (bin
        /// widths, decimation plans, eye windows) need to know that the
        /// boundary happened even when the rate happens to come back to
        /// the value they already had — which a double comparison cannot
        /// tell them. The counter never goes backwards and never repeats.
        /// </summary>
        public static long RateEpoch
        {
            get { return Interlocked.Read(ref _rateEpoch); }
        }

        private static long _rateEpoch;

        internal static void AdvanceRateEpoch()
        {
            Interlocked.Increment(ref _rateEpoch);
        }

        internal static void AdvanceMsoBoundaryEpoch()
        {
            Interlocked.Increment(ref _msoBoundaryEpoch);
        }

        // Advances only on 0->1, before the first subscriber becomes visible.
        // Capture this before processing and carry it with the resulting data;
        // it is a software freshness boundary, not evidence of wire loss.
        public static long MsoSubscriptionEpoch
        {
            get { return Interlocked.Read(ref _msoSubscriptionEpoch); }
        }

        /// <summary>True while at least one window holds a Tap (live FFT,
        /// STFT, or direct planar / triggered stream consumer).</summary>
        public static bool HasSubscribers
        {
            get { return Volatile.Read(ref _subscribers) > 0; }
        }

        /// <summary>True while a live FFT snapshot subscriber is active.</summary>
        public static bool HasFftSnapshotSubscribers
        {
            get { return Volatile.Read(ref _fftSubscribers) > 0; }
        }

        /// <summary>True while a live STFT waterfall subscriber is active.</summary>
        public static bool HasStftStreamSubscribers
        {
            get { return Volatile.Read(ref _stftSubscribers) > 0; }
        }

        internal static void UpdatePlanarProcessing(
            Enf.OcsFFT.Core.Signals.AcquireMode acquireMode,
            int decimFactor,
            int avgCount)
        {
            lock (_planarFftGate)
            {
                if (_planarFftTap != null)
                    _planarFftTap.SetAcquisitionProcessing(acquireMode, decimFactor, avgCount);
            }
            lock (_planarStftGate)
            {
                if (_planarStftTap != null)
                    _planarStftTap.SetAcquisitionProcessing(acquireMode, decimFactor, avgCount);
            }
        }

        internal static void AttachPlanarFftTap(PlanarFftTap tap, long runId, bool eligible)
        {
            lock (_planarFftGate)
            {
                _planarFftTap = tap;
                _planarFftRunId = tap != null ? runId : 0L;
                _planarFftEligible = tap != null && eligible;
            }
        }

        internal static void SetPlanarFftEligible(long runId, bool eligible)
        {
            lock (_planarFftGate)
            {
                if (_planarFftTap != null && _planarFftRunId == runId)
                    _planarFftEligible = eligible;
            }
        }

        internal static void ClearPlanarFftTap()
        {
            lock (_planarFftGate)
            {
                _planarFftTap = null;
                _planarFftRunId = 0L;
                _planarFftEligible = false;
            }
        }

        private static PlanarFftTap AcquireActivePlanarFftTap(ScopeTapRunHeader owner)
        {
            if (owner == null || !owner.Running) return null;
            lock (_planarFftGate)
            {
                if (_planarFftTap == null || !_planarFftEligible || _planarFftRunId != owner.RunId)
                    return null;
                return object.ReferenceEquals(Current, owner) ? _planarFftTap : null;
            }
        }

        internal static bool IsPlanarFftActiveFor(ScopeTapRunHeader owner)
        {
            return AcquireActivePlanarFftTap(owner) != null;
        }

        internal static bool IsPlanarFftEpochCurrent(ScopeTapRunHeader owner, int channel, long epochToken)
        {
            PlanarFftTap tap = AcquireActivePlanarFftTap(owner);
            if (tap == null) return false;
            return tap.IsEpochCurrent(channel, epochToken) && object.ReferenceEquals(Current, owner);
        }

        internal static bool TryGetPlanarFftCursor(ScopeTapRunHeader owner, int channel,
            out long publishedG, out long epochToken)
        {
            publishedG = 0L;
            epochToken = 0L;
            PlanarFftTap tap = AcquireActivePlanarFftTap(owner);
            if (tap == null) return false;
            if (!tap.TryGetCursor(channel, out publishedG, out epochToken)) return false;
            return object.ReferenceEquals(Current, owner);
        }

        internal static bool TrySnapshotLatestPlanarFft(ScopeTapRunHeader owner, int channel,
            double[] dest, out PlanarFftSnapshotInfo info)
        {
            info = default(PlanarFftSnapshotInfo);
            PlanarFftTap tap = AcquireActivePlanarFftTap(owner);
            if (tap == null) return false;
            if (!tap.TrySnapshotLatest(channel, dest, out info)) return false;
            return object.ReferenceEquals(Current, owner);
        }

        internal static bool TrySnapshotPlanarFftAtEnd(ScopeTapRunHeader owner, int channel,
            double[] dest, long exactEndExclusive, out PlanarFftSnapshotInfo info)
        {
            info = default(PlanarFftSnapshotInfo);
            PlanarFftTap tap = AcquireActivePlanarFftTap(owner);
            if (tap == null) return false;
            if (!tap.TrySnapshotAtEnd(channel, dest, exactEndExclusive, out info)) return false;
            return object.ReferenceEquals(Current, owner);
        }

        internal static bool TrySnapshotPlanarMso(ScopeTapRunHeader owner, int maxSamples,
            out double[][] analog, out double sampleRateHz, out long endPublishedG, out string refusal)
        {
            analog = null;
            sampleRateHz = 0.0;
            endPublishedG = 0L;
            refusal = null;
            PlanarFftTap tap = AcquireActivePlanarFftTap(owner);
            if (tap == null) return false;
            if (maxSamples <= 0)
            {
                refusal = "Scope Tap snapshot depth must be positive.";
                return false;
            }
            int chLimit = _channels.Length;
            int cap = Math.Min(maxSamples, MaxRetainedMsoScratchSamples);
            var buffers = new double[chLimit][];
            try
            {
                for (int i = 0; i < chLimit; i++)
                    buffers[i] = RentMsoScratch(i, cap);
                int copied, channelMask;
                if (!tap.TrySnapshotSynchronizedTail(cap, buffers, out copied, out channelMask, out endPublishedG, out sampleRateHz, out refusal))
                    return false;
                if (!object.ReferenceEquals(Current, owner))
                {
                    refusal = "Scope Tap header changed during planar snapshot; wait and retry.";
                    return false;
                }
                if (copied <= 0 || channelMask == 0) return false;
                var result = new double[chLimit][];
                for (int i = 0; i < chLimit; i++)
                {
                    if ((channelMask & (1 << i)) != 0)
                    {
                        if (copied == buffers[i].Length)
                        {
                            result[i] = buffers[i];
                            buffers[i] = null;
                        }
                        else
                        {
                            var exact = new double[copied];
                            Array.Copy(buffers[i], 0, exact, 0, copied);
                            result[i] = exact;
                        }
                    }
                }
                analog = result;
                return true;
            }
            finally
            {
                for (int i = 0; i < chLimit; i++)
                    ReturnMsoScratch(i, buffers[i]);
            }
        }

        internal static bool TrySnapshotPlanarMsoReusing(ScopeTapRunHeader owner, int maxSamples,
            double[][] reusableSlots, out double[][] analog, out double sampleRateHz,
            out long endPublishedG, out string refusal)
        {
            analog = null;
            sampleRateHz = 0.0;
            endPublishedG = 0L;
            refusal = null;
            if (reusableSlots == null)
                return TrySnapshotPlanarMso(owner, maxSamples, out analog, out sampleRateHz, out endPublishedG, out refusal);

            PlanarFftTap tap = AcquireActivePlanarFftTap(owner);
            if (tap == null) return false;
            if (maxSamples <= 0)
            {
                refusal = "Scope Tap snapshot depth must be positive.";
                return false;
            }
            int chLimit = _channels.Length;
            int cap = Math.Min(maxSamples, MaxRetainedMsoScratchSamples);
            if (reusableSlots.Length < chLimit)
                return TrySnapshotPlanarMso(owner, maxSamples, out analog, out sampleRateHz, out endPublishedG, out refusal);

            for (int i = 0; i < chLimit; i++)
            {
                if (reusableSlots[i] == null || reusableSlots[i].Length != cap)
                    reusableSlots[i] = new double[cap];
            }

            int copied, channelMask;
            if (!tap.TrySnapshotSynchronizedTail(cap, reusableSlots, out copied, out channelMask, out endPublishedG, out sampleRateHz, out refusal))
                return false;
            if (!object.ReferenceEquals(Current, owner))
            {
                refusal = "Scope Tap header changed during planar snapshot; wait and retry.";
                return false;
            }
            if (copied <= 0 || channelMask == 0) return false;

            var result = new double[chLimit][];
            for (int i = 0; i < chLimit; i++)
            {
                if ((channelMask & (1 << i)) != 0)
                {
                    if (copied == cap)
                    {
                        result[i] = reusableSlots[i];
                    }
                    else
                    {
                        var exact = new double[copied];
                        Array.Copy(reusableSlots[i], 0, exact, 0, copied);
                        result[i] = exact;
                    }
                }
            }
            analog = result;
            return true;
        }

        internal static void AttachPlanarStftTap(PlanarStftTap tap, long runId, bool eligible)
        {
            lock (_planarStftGate)
            {
                _planarStftTap = tap;
                _planarStftRunId = tap != null ? runId : 0L;
                _planarStftEligible = tap != null && eligible;
            }
        }

        internal static void SetPlanarStftEligible(long runId, bool eligible)
        {
            lock (_planarStftGate)
            {
                if (_planarStftTap != null && _planarStftRunId == runId)
                    _planarStftEligible = eligible;
            }
        }

        internal static void ClearPlanarStftTap()
        {
            lock (_planarStftGate)
            {
                _planarStftTap = null;
                _planarStftRunId = 0L;
                _planarStftEligible = false;
            }
        }

        private static PlanarStftTap AcquireActivePlanarStftTap(ScopeTapRunHeader owner)
        {
            if (owner == null || !owner.Running) return null;
            lock (_planarStftGate)
            {
                if (_planarStftTap == null || !_planarStftEligible || _planarStftRunId != owner.RunId)
                    return null;
                return object.ReferenceEquals(Current, owner) ? _planarStftTap : null;
            }
        }

        internal static bool IsPlanarStftActiveFor(ScopeTapRunHeader owner)
        {
            return AcquireActivePlanarStftTap(owner) != null;
        }

        internal static bool TryGetPlanarStftHead(ScopeTapRunHeader owner, out PlanarStftHeadInfo head)
        {
            head = default(PlanarStftHeadInfo);
            PlanarStftTap tap = AcquireActivePlanarStftTap(owner);
            if (tap == null) return false;
            if (!tap.TryGetHead(out head)) return false;
            return object.ReferenceEquals(Current, owner);
        }

        internal static bool IsPlanarStftChannelEpochCurrent(ScopeTapRunHeader owner, int channel, PlanarStftChannelEpoch epoch)
        {
            PlanarStftTap tap = AcquireActivePlanarStftTap(owner);
            return tap != null && tap.IsChannelEpochCurrent(channel, epoch) && object.ReferenceEquals(Current, owner);
        }

        internal static bool TryReadNewPlanarStft(ScopeTapRunHeader owner, int channel,
            long fromG, double expectedSampleRateHz, long expectedGeneration,
            double[] dest, out PlanarStftReadResult result)
        {
            return TryReadNewPlanarStftAtEnd(owner, channel, fromG, -1L,
                expectedSampleRateHz, expectedGeneration, dest, out result);
        }

        internal static bool TryReadNewPlanarStftAtEnd(ScopeTapRunHeader owner, int channel,
            long fromG, long maxEndExclusiveG, double expectedSampleRateHz, long expectedGeneration,
            double[] dest, out PlanarStftReadResult result)
        {
            return TryReadNewPlanarStftAtEnd(owner, channel, fromG, maxEndExclusiveG,
                expectedSampleRateHz, expectedGeneration, -1L, dest, out result);
        }

        internal static bool TryReadNewPlanarStftAtEnd(ScopeTapRunHeader owner, int channel,
            long fromG, long maxEndExclusiveG, double expectedSampleRateHz, long expectedGeneration,
            long expectedProcessingRevision, double[] dest, out PlanarStftReadResult result)
        {
            return TryReadNewPlanarStftAtEnd(owner, channel, fromG, maxEndExclusiveG, expectedSampleRateHz,
                expectedGeneration, expectedProcessingRevision, null, dest, out result);
        }

        internal static bool TryReadNewPlanarStftAtEnd(ScopeTapRunHeader owner, int channel,
            long fromG, long maxEndExclusiveG, double expectedSampleRateHz, long expectedGeneration,
            long expectedProcessingRevision, PlanarStftChannelEpoch? expectedChannelEpoch,
            double[] dest, out PlanarStftReadResult result)
        {
            result = default(PlanarStftReadResult);
            PlanarStftTap tap = AcquireActivePlanarStftTap(owner);
            if (tap == null) return false;
            if (!tap.TryReadNewAtEnd(channel, fromG, maxEndExclusiveG,
                expectedSampleRateHz, expectedGeneration, dest, true, expectedProcessingRevision, expectedChannelEpoch, out result))
                return false;
            return object.ReferenceEquals(Current, owner);
        }

        private static long _liveTickMaxMs;

        /// <summary>R282at-B9: the FFT live tick's own cost ceiling — the
        /// B8 bench's tax was NUMBERED, not owned: fft=1 read fps median
        /// 32 / gN median 5 against 44 / 0 with it off (119 rows, both
        /// ladders), for a 4096-point block at 250 ms. RecordLiveTickMs
        /// carries the tick's RunAnalysis cost; the scope's census prints
        /// it as fftms=. Arms at a live session start.</summary>
        public static void RecordLiveTickMs(double ms)
        {
            long val = (long)ms;
            long cur;
            do
            {
                cur = _liveTickMaxMs;
                if (val <= cur) return;
            }
            while (System.Threading.Interlocked.CompareExchange(ref _liveTickMaxMs, val, cur) != cur);
        }

        /// <summary>The live tick's worst cost, ms, since the live start.</summary>
        public static double LiveTickMaxMs
        {
            get { return Volatile.Read(ref _liveTickMaxMs); }
        }

        /// <summary>Arms the meter at a live session start.</summary>
        public static void ResetLiveTickMax()
        {
            Volatile.Write(ref _liveTickMaxMs, 0);
        }

        /// <summary>F-43: total lag samples summed over all tap channels — the
        /// hint the FFT analyzer shows live (wraps past unread cursors).</summary>
        public static long LagSamplesTotal
        {
            get
            {
                long sum = 0;
                for (int ch = 0; ch < _channels.Length; ch++)
                {
                    ScopeTapLockReport r = _channels[ch].LockReport();
                    if (r != null) sum += r.LagSamplesTotal;
                }
                lock (_planarStftGate)
                {
                    if (_planarStftTap != null) sum += _planarStftTap.TotalLagSamples;
                }
                return sum;
            }
        }

        private static int _liveFftBlockSamples = 65536;

        /// <summary>R71 (C34): the FFT analyzer's CURRENT block size, the
        /// number the scope's low-rate bin sentence divides by. The
        /// analyzer publishes at construction and at every selection; the
        /// initial value is the analyzer's OWN default (65536, its
        /// _blockIndex = 2) so the sentence is right even before the
        /// window opens — one number, two places, pinned together. The
        /// hub is the only channel: no window-to-window coupling.</summary>
        public static int LiveFftBlockSamples
        {
            get { return Volatile.Read(ref _liveFftBlockSamples); }
            set { Volatile.Write(ref _liveFftBlockSamples, value); }
        }

        internal enum TapKind
        {
            General,
            FftSnapshot,
            StftStream
        }

        /// <summary>A subscription handle. Dispose releases it — the scope
        /// stops copying the moment the last handle dies.</summary>
        public sealed class Tap : IDisposable
        {
            private readonly TapKind _kind;
            private int _released;

            internal Tap(TapKind kind)
            {
                _kind = kind;
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _released, 1) == 0)
                {
                    lock (_subscriberGate)
                    {
                        Interlocked.Decrement(ref _subscribers);
                        if (_kind == TapKind.FftSnapshot) Interlocked.Decrement(ref _fftSubscribers);
                        else if (_kind == TapKind.StftStream) Interlocked.Decrement(ref _stftSubscribers);
                        else Interlocked.Decrement(ref _generalSubscribers);
                    }
                }
            }
        }

        /// <summary>Hold a full-stream / direct-planar Tap for consumers (MSO,
        /// Measurement Suite, DSP Lab, Eye/Jitter, Expansion Hub, RF Lab).</summary>
        public static Tap Subscribe()
        {
            var tap = new Tap(TapKind.General);
            lock (_subscriberGate)
            {
                // Serialize the transition with other Subscribe/Dispose calls;
                // no new tap may observe the old epoch after it returns.
                if (_subscribers == 0 || _generalSubscribers == 0)
                    Interlocked.Increment(ref _msoSubscriptionEpoch);
                Interlocked.Increment(ref _subscribers);
                Interlocked.Increment(ref _generalSubscribers);
            }
            return tap;
        }

        /// <summary>M1: Hold a live-FFT snapshot Tap. Reads ride PlanarFftTap
        /// directly during rolling planar sessions.</summary>
        public static Tap SubscribeFftSnapshot()
        {
            var tap = new Tap(TapKind.FftSnapshot);
            lock (_subscriberGate)
            {
                if (_subscribers == 0 || (_generalSubscribers == 0 && _fftSubscribers == 0))
                    Interlocked.Increment(ref _msoSubscriptionEpoch);
                Interlocked.Increment(ref _subscribers);
                Interlocked.Increment(ref _fftSubscribers);
            }
            return tap;
        }

        /// <summary>Option B: Hold a live-STFT stream Tap. Reads ride PlanarStftTap
        /// directly during rolling planar sessions.</summary>
        public static Tap SubscribeStftStream()
        {
            var tap = new Tap(TapKind.StftStream);
            lock (_subscriberGate)
            {
                if (_subscribers == 0) Interlocked.Increment(ref _msoSubscriptionEpoch);
                Interlocked.Increment(ref _subscribers);
                Interlocked.Increment(ref _stftSubscribers);
            }
            return tap;
        }

        private static ScopeTapRunHeader _header =
            new ScopeTapRunHeader(0, 0, 0.0, "", false, 0,
                Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default);
        private static readonly object _planarReadOnlyGate = new object();
        private static PlanarLiveReadOnlyTap _planarLiveReadOnlyTap;

        // R280 (the hardware-FFT parity) + R152 (the app owns the
        // connection): the LIVE board of the app session — BoardSession
        // publishes the handle here on open and clears it at app exit.
        // Reader windows NEVER open their own device (the one-session
        // law; one serial port, one listener — physics). Volatile: a
        // reader sees the session or none, never a torn state. Null =
        // no board session is open (a scope run may still ride
        // synthetic sources; the Digital Output rack can open the
        // session itself).
        private static volatile Enf.OcsFFT.Transport.EnfDevice _liveBoard;

        /// <summary>The live ENF board of the app session (null when no
        /// session is open). Read it, do not Dispose it — BoardSession
        /// owns the lifecycle.</summary>
        public static Enf.OcsFFT.Transport.EnfDevice LiveBoard
        {
            get { return _liveBoard; }
        }

        /// <summary>BoardSession publishes the session's board (on open)
        /// or clears it (at app exit). Nobody else calls this.</summary>
        public static void SetLiveBoard(Enf.OcsFFT.Transport.EnfDevice board)
        {
            _liveBoard = board;
        }

        /// <summary>The current run's header (an atomic reference read —
        /// old run or new run, never a torn pair).</summary>
        public static ScopeTapRunHeader Current
        {
            get { return Volatile.Read(ref _header); }
        }

        /// <summary>
        /// Current live planar read capability, if the active Scope run owns a
        /// PlanarLiveSession. Consumers receive copied synchronized blocks only;
        /// this property never exposes the session, store, or device.
        /// </summary>
        public static PlanarLiveReadOnlyTap LivePlanarReadOnlyTap
        {
            get
            {
                ScopeTapRunHeader header = Current;
                PlanarLiveReadOnlyTap tap = Volatile.Read(ref _planarLiveReadOnlyTap);
                return header != null && header.Running && tap != null && !tap.IsRetired
                    && tap.RunId == header.RunId ? tap : null;
            }
        }

        /// <summary>Publish the Scope-owned session as a read-only planar capability for its active run.</summary>
        internal static bool AttachPlanarLiveReadOnlyTap(PlanarLiveSession session, ScopeTapRunHeader owner)
        {
            if (session == null || owner == null || owner.RunId <= 0) return false;
            PlanarLiveReadOnlyTap created;
            try { created = session.CreateReadOnlyTap(owner.RunId); }
            catch (ObjectDisposedException) { return false; }

            PlanarLiveReadOnlyTap previous;
            lock (_planarReadOnlyGate)
            {
                ScopeTapRunHeader now = Current;
                if (now == null || !now.Running || now.RunId != owner.RunId
                    || !object.ReferenceEquals(now.Producer, owner.Producer))
                {
                    created.Retire();
                    return false;
                }
                previous = _planarLiveReadOnlyTap;
                Volatile.Write(ref _planarLiveReadOnlyTap, created);
            }
            if (previous != null) previous.Retire();
            return true;
        }

        private static long _runId;
        private static readonly object _startGate = new object();

        // The check is repeated under the channel gate before a feed or gap
        // mutates a ring; an overlapping restart stamps/clears under that gate.
        internal static bool IsFeedStillActive(ScopeTapRunHeader expected)
        {
            ScopeTapRunHeader now = Current;
            return expected != null && now.Running && now.RunId == expected.RunId
                && object.ReferenceEquals(now.Producer, expected.Producer);
        }

        /// <summary>R669 (B9): is ANY run currently accepting feeds? The
        /// unstamped compatibility path cannot name the run it belongs
        /// to, so it cannot be matched by RunId; the one thing it can
        /// still be asked is whether a run is live at all. After STOP
        /// the answer is no, and that is enough to refuse the tail.</summary>
        internal static bool AnyFeedActive()
        {
            ScopeTapRunHeader now = Current;
            return now != null && now.Running;
        }

        private static bool CanMutate(ScopeTapRunHeader now, ScopeTapProducer producer, bool guarded)
        {
            return now.Running && (guarded
                ? producer != null && object.ReferenceEquals(now.Producer, producer)
                : now.Producer == null);
        }

        /// <summary>The scope calls this when a run starts (rolling or
        /// triggered alike). Clears the rings — a new run is a new signal;
        /// stale history must never leak into a new analysis. GPT-F05:
        /// the run's provenance rides the header from sample zero (built
        /// from the echoed configure + the actual processing path, never
        /// the UI labels); the hub stamps its OWN new RunId on it — the
        /// caller can never plant a stale id.</summary>
        // Compatibility start still replaces the current run with an
        // explicitly unguarded one. Real scope producers use the overload
        // returning a lease; unguarded updates/feeds/stops cannot mutate it.
        public static void RunStarted(int channels, double sampleRateHz, string mode,
            int resolutionBits, AcquisitionProvenance provenance, string[] units = null)
        {
            ScopeTapProducer ignored;
            StartRun(channels, sampleRateHz, mode, resolutionBits, provenance, false, out ignored, units);
        }

        /// <summary>Start a lease-protected run; retain the returned producer
        /// on the worker or triggered callback that actually owns the data.</summary>
        public static void RunStarted(int channels, double sampleRateHz, string mode,
            int resolutionBits, AcquisitionProvenance provenance, out ScopeTapProducer producer,
            string[] units = null)
        {
            StartRun(channels, sampleRateHz, mode, resolutionBits, provenance, true, out producer, units);
        }

        private static void StartRun(int channels, double sampleRateHz, string mode,
            int resolutionBits, AcquisitionProvenance provenance, bool guarded,
            out ScopeTapProducer producer, string[] units = null)
        {
            if (channels < 0) throw new ArgumentOutOfRangeException("channels");
            Enf.OcsFFT.Core.NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            lock (_startGate)
            {
                // Start/clear/publish must not interleave with another Start.
                // The ring's own gate prevents an older in-flight feed from
                // crossing the clear even when the header has not yet swapped.
                long id = Interlocked.Increment(ref _runId);
                ScopeTapProducer next = guarded ? new ScopeTapProducer() : null;
                lock (_planarReadOnlyGate)
                {
                    PlanarLiveReadOnlyTap previous = _planarLiveReadOnlyTap;
                    Volatile.Write(ref _planarLiveReadOnlyTap, null);
                    if (previous != null) previous.Retire();
                    for (int ch = 0; ch < _channels.Length; ch++) _channels[ch].Clear(id);
                    Volatile.Write(ref _header,
                        new ScopeTapRunHeader(id, channels, sampleRateHz, mode, true, resolutionBits,
                            (provenance ?? AcquisitionProvenance.Default).WithRunId(id), null, next, units));
                }
                producer = next;
            }
        }

        /// <summary>R262: the ADC resolution changed mid-run (the scope's
        /// combo) — the header swaps atomically, the same run's rings and
        /// cursor stay put; the next analysis reads the new value. GPT-F05:
        /// the bits ride the provenance's signature too (the quantization
        /// numbers change meaning — the F-04 cursor retires the block).</summary>
        public static void SetResolution(int resolutionBits)
        {
            SetResolutionCore(null, false, resolutionBits);
        }

        /// <summary>Update the matching run's selected resolution, including
        /// its retained stopped view. An old scope cannot change a newer run.</summary>
        public static bool TrySetResolution(ScopeTapProducer producer, int resolutionBits)
        {
            return SetResolutionCore(producer, true, resolutionBits);
        }

        private static bool SetResolutionCore(ScopeTapProducer producer, bool guarded, int resolutionBits)
        {
            ScopeTapRunHeader now, updated;
            do
            {
                now = Volatile.Read(ref _header);
                if (guarded ? producer == null || !object.ReferenceEquals(now.Producer, producer)
                            : now.Producer != null) return false;
                AcquisitionProvenance nextProvenance = now.Provenance.WithBits(resolutionBits);
                object epoch = resolutionBits == now.ResolutionBits
                    && string.Equals(nextProvenance.Signature, now.Provenance.Signature, StringComparison.Ordinal)
                    ? now.MsoFeedEpoch : null;
                if (guarded && epoch != null) return true;
                updated = new ScopeTapRunHeader(now.RunId, now.Channels, now.SampleRateHz,
                    now.Mode, now.Running, resolutionBits, nextProvenance, epoch, now.Producer, now.Units);
            } while (Interlocked.CompareExchange(ref _header, updated, now) != now);
            return true;
        }

        /// <summary>LX-01: update per-channel display units ("V", "A", ...) on
        /// the active run header atomically.</summary>
        public static void SetChannelUnits(string[] units)
        {
            SetChannelUnitsCore(null, false, units);
        }

        public static bool TrySetChannelUnits(ScopeTapProducer producer, string[] units)
        {
            return SetChannelUnitsCore(producer, true, units);
        }

        private static bool SetChannelUnitsCore(ScopeTapProducer producer, bool guarded, string[] units)
        {
            bool changedAny = false;
            bool[] changedMask = new bool[3];
            ScopeTapRunHeader now, updated;
            do
            {
                now = Volatile.Read(ref _header);
                if (guarded ? producer == null || !object.ReferenceEquals(now.Producer, producer)
                            : now.Producer != null) return false;
                string[] nextUnits = new string[3];
                changedAny = false;
                for (int i = 0; i < 3; i++)
                {
                    string u = (units != null && i < units.Length)
                        ? Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(units[i]) : "V";
                    nextUnits[i] = u;
                    changedMask[i] = !string.Equals(now.UnitOf(i), u, StringComparison.Ordinal);
                    if (changedMask[i])
                        changedAny = true;
                }
                if (!changedAny) return true;
                var nextProvenance = now.Provenance.WithUnits(nextUnits);
                updated = new ScopeTapRunHeader(now.RunId, now.Channels, now.SampleRateHz,
                    now.Mode, now.Running, now.ResolutionBits, nextProvenance, null, now.Producer, nextUnits);
            } while (Interlocked.CompareExchange(ref _header, updated, now) != now);
            for (int i = 0; i < Channels.Length && i < changedMask.Length; i++)
            {
                if (changedMask[i]) Channels[i].MarkMetadataBoundary();
            }
            return true;
        }

        /// <summary>R282as (his bench verdict, the exactly-2x round): the
        /// ACQUIRED stream's rate changed (the acquire mode's own
        /// output-per-raw ratio — HighRes halves the stream) — the header
        /// swaps atomically, the same run's rings and cursor stay put; the
        /// next analysis reads the honest rate. The old fixed grid-rate
        /// announcement fed the analyzers halved chunks stamped at the
        /// full rate: every tone in the FFT pane read exactly 2x.</summary>
        public static void SetStreamRate(double sampleRateHz)
        {
            SetStreamRateCore(null, false, sampleRateHz);
        }

        /// <summary>Announce the acquired clock only for the owning live run.</summary>
        public static bool TrySetStreamRate(ScopeTapProducer producer, double sampleRateHz)
        {
            return SetStreamRateCore(producer, true, sampleRateHz);
        }

        private static bool SetStreamRateCore(ScopeTapProducer producer, bool guarded, double sampleRateHz)
        {
            Enf.OcsFFT.Core.NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            bool rateChanged = false;
            ScopeTapRunHeader now, updated;
            do
            {
                now = Volatile.Read(ref _header);
                if (!CanMutate(now, producer, guarded)) return false;
                // Avoid allocating a new header on every steady-state slice.
                if (guarded && sampleRateHz == now.SampleRateHz
                    && sampleRateHz == now.Provenance.EffectiveSampleRateHz) return true;
                AcquisitionProvenance nextProvenance = now.Provenance.WithRate(sampleRateHz);
                object epoch = sampleRateHz == now.SampleRateHz
                    && string.Equals(nextProvenance.Signature, now.Provenance.Signature, StringComparison.Ordinal)
                    ? now.MsoFeedEpoch : null;
                // R654 (F4): the rate really moved -> the epoch moves with
                // it, before the header is published, so no consumer can
                // read the new rate under the old epoch.
                rateChanged = sampleRateHz != now.SampleRateHz;
                if (rateChanged) AdvanceRateEpoch();
                updated = new ScopeTapRunHeader(now.RunId, now.Channels, sampleRateHz,
                    now.Mode, now.Running, now.ResolutionBits, nextProvenance, epoch, now.Producer, now.Units);
            } while (Interlocked.CompareExchange(ref _header, updated, now) != now);
            if (rateChanged)
            {
                for (int i = 0; i < Channels.Length; i++) Channels[i].MarkMetadataBoundary();
            }
            return true;
        }

        /// <summary>GPT-F05: the run's provenance changed mid-run (the
        /// acquire mode / the decim factor adopted at the drain's tick
        /// head — the representation the scope is ABOUT to feed). ONE
        /// atomic swap carries the provenance AND its effective rate
        /// together (the pair law), and the hub restamps its own RunId.
        /// Only the producer-guarded overload can reject a retired worker;
        /// the legacy entry point is unverified and cannot mutate a guarded
        /// run. Announce before feeding the new representation.</summary>
        public static void SetProvenance(AcquisitionProvenance provenance)
        {
            SetProvenanceCore(null, false, provenance);
        }

        /// <summary>Announce provenance only for the producer that owns the
        /// live run; a CAS retry rechecks that ownership after every race.</summary>
        public static bool TrySetProvenance(ScopeTapProducer producer, AcquisitionProvenance provenance)
        {
            return SetProvenanceCore(producer, true, provenance);
        }

        private static bool SetProvenanceCore(ScopeTapProducer producer, bool guarded,
            AcquisitionProvenance provenance)
        {
            if (provenance == null) throw new ArgumentNullException("provenance");
            if (guarded && (double.IsNaN(provenance.EffectiveSampleRateHz)
                || double.IsInfinity(provenance.EffectiveSampleRateHz)
                || provenance.EffectiveSampleRateHz <= 0)) return false;
            ScopeTapRunHeader now, updated;
            do
            {
                now = Volatile.Read(ref _header);
                if (!CanMutate(now, producer, guarded)) return false;
                AcquisitionProvenance nextProvenance = provenance.WithRunId(now.RunId);
                // A UI resolution change may race the worker's frozen tick.
                // The single CAS header must never carry contradictory bits.
                if (guarded && nextProvenance.AdcResolutionBits != now.ResolutionBits)
                    nextProvenance = nextProvenance.WithBits(now.ResolutionBits);
                object epoch = provenance.EffectiveSampleRateHz == now.SampleRateHz
                    && string.Equals(nextProvenance.Signature, now.Provenance.Signature, StringComparison.Ordinal)
                    ? now.MsoFeedEpoch : null;
                if (guarded && epoch != null) return true;
                updated = new ScopeTapRunHeader(now.RunId, now.Channels, provenance.EffectiveSampleRateHz,
                    now.Mode, now.Running, now.ResolutionBits, nextProvenance, epoch, now.Producer, now.Units);
            } while (Interlocked.CompareExchange(ref _header, updated, now) != now);
            return true;
        }

        /// <summary>The scope calls this when the run stops. The rings KEEP
        /// their data — the last block stays analyzable after Stop (the
        /// bench habit); the next RunStarted clears them.</summary>
        public static void RunStopped()
        {
            StopCore(null, false);
        }

        /// <summary>Stop only the live run belonging to this producer.</summary>
        public static bool TryRunStopped(ScopeTapProducer producer)
        {
            return StopCore(producer, true);
        }

        private static bool StopCore(ScopeTapProducer producer, bool guarded)
        {
            // R19/V2 S3-07: the same CAS law — a stop racing a mid-run
            // rate/provenance announce must not lose the Running=false the
            // stop just wrote (FFT/STFT kept spinning on a stopped scope).
            ScopeTapRunHeader now, updated;
            while (true)
            {
                lock (_planarReadOnlyGate)
                {
                    now = Volatile.Read(ref _header);
                    if (!CanMutate(now, producer, guarded)) return false;
                    PlanarLiveReadOnlyTap planar = _planarLiveReadOnlyTap;
                    if (planar != null && planar.RunId == now.RunId)
                    {
                        Volatile.Write(ref _planarLiveReadOnlyTap, null);
                        planar.Retire();
                    }
                    updated = new ScopeTapRunHeader(now.RunId, now.Channels, now.SampleRateHz,
                        now.Mode, false, now.ResolutionBits, now.Provenance, now.MsoFeedEpoch, now.Producer, now.Units);
                    if (Interlocked.CompareExchange(ref _header, updated, now) == now) break;
                }
            }
            // Snapshot without waiting for channel locks. Logging can block
            // on I/O or the shared logger gate, so it also runs off the UI.
            // Missing/late diagnostics are explicitly counted, not fabricated.
            if (now.RunId != 0) QueueStopLockReports(now.RunId);
            return true;
        }

        // Bound queued diagnostic work; this never drops acquisition samples.
        private const int MaxPendingStopReports = 8;
        private static int _pendingStopReports;
        private static int _skippedStopReports;

        /// <summary>Lifetime count of stop diagnostic batches not queued;
        /// Int32.MaxValue means at least that many. Not a sample-loss count.</summary>
        public static int SkippedStopLockReports { get { return Volatile.Read(ref _skippedStopReports); } }

        private static void CountSkippedStopReport()
        {
            int old;
            do
            {
                old = Volatile.Read(ref _skippedStopReports);
                if (old == int.MaxValue) return;
            } while (Interlocked.CompareExchange(ref _skippedStopReports, old + 1, old) != old);
        }

        private static void QueueStopLockReports(long runId)
        {
            if (Interlocked.Increment(ref _pendingStopReports) > MaxPendingStopReports)
            {
                Interlocked.Decrement(ref _pendingStopReports);
                CountSkippedStopReport();
                return;
            }
            try
            {
                ScopeTapLockReport[] reports = new ScopeTapLockReport[_channels.Length];
                byte[] unavailable = new byte[_channels.Length]; // 1=busy, 2=replaced run
                for (int ch = 0; ch < _channels.Length; ch++)
                {
                    bool stale;
                    if (!_channels[ch].TryLockReportForRun(runId, out reports[ch], out stale)) unavailable[ch] = 1;
                    else if (stale) unavailable[ch] = 2;
                }
                bool queued = ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        for (int ch = 0; ch < reports.Length; ch++)
                        {
                            ScopeTapLockReport r = reports[ch];
                            if (unavailable[ch] != 0)
                            {
                                Enf.OcsFFT.Core.Log.Warn("Tap lock stats CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                                    + " run=" + runId.ToString(CultureInfo.InvariantCulture)
                                    + (unavailable[ch] == 1 ? " unavailable: channel gate busy." : " unavailable: a newer run already reset the channel."));
                            }
                            else if (r != null && r.CopyInHold.Count > 0)
                            {
                                Enf.OcsFFT.Core.Log.Info("Tap lock stats CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                                    + " run=" + runId.ToString(CultureInfo.InvariantCulture) + ": " + r.Describe()
                                    + " — GPT-F15 stage 1 (measurement first; the redesign needs these numbers)");
                            }
                        }
                        int skipped = SkippedStopLockReports;
                        if (skipped > 0)
                            Enf.OcsFFT.Core.Log.Warn("Tap stop diagnostic batches skipped (lifetime): "
                                + (skipped == int.MaxValue ? "at least " : "") + skipped.ToString(CultureInfo.InvariantCulture)
                                + "; this is not a count of lost samples.");
                    }
                    catch (Exception) { CountSkippedStopReport(); }
                    finally { Interlocked.Decrement(ref _pendingStopReports); }
                });
                if (!queued)
                {
                    CountSkippedStopReport();
                    Interlocked.Decrement(ref _pendingStopReports);
                }
            }
            catch (Exception)
            {
                CountSkippedStopReport();
                Interlocked.Decrement(ref _pendingStopReports);
            }
        }

        /// <summary>GPT-F15: one channel's tap-lock evidence, live (the
        /// bench's on-demand read; RunStopped logs the same line at
        /// stop). Null for an out-of-range channel.</summary>
        public static ScopeTapLockReport LockStats(int channel)
        {
            if (channel < 0 || channel >= _channels.Length) return null;
            return _channels[channel].LockReport();
        }

        /// <summary>GPT-F14 (the report's provenance item): feed one
        /// channel's acquired chunk and NAME THE FRONT END that shaped
        /// it. The scope passes the SAME ScopeChannel instance whose
        /// Process just ran on this chunk (every feed path — the
        /// rolling drain, the triggered windows, the stream reader —
        /// processes through _chanCfg before feeding); the hub latches
        /// the channel's observed immutable snapshot beside the data. A
        /// concurrent config change or delayed display can differ from what
        /// Process applied; the label is not proof. Pass null ONLY for a
        /// feed that genuinely bypassed the channel front end — it latches the RAW verdict, and that is
        /// the ONLY state the RAW/pre-coupling phrase may be displayed
        /// for (the old silent 2-arg form is GONE: a feed that does not
        /// name its front end does not compile).</summary>
        public static void FeedChunk(int channel, double[] chunk, ScopeChannel frontEnd)
        {
            ScopeTapRunHeader now = Current;
            if (!CanMutate(now, null, false)) return;
            PublishChunk(now, channel, chunk, frontEnd, null);
        }

        /// <summary>Feed only the lease owner's current live run. The caller
        /// must retain the lease before asynchronous work begins.</summary>
        public static bool TryFeedChunk(ScopeTapProducer producer, int channel,
            double[] chunk, ScopeChannel frontEnd)
        {
            ScopeTapRunHeader now = Current;
            return CanMutate(now, producer, true)
                && !string.Equals(now.Mode, "triggered", StringComparison.Ordinal)
                && PublishChunk(now, channel, chunk, frontEnd, null);
        }

        /// <summary>Publish one member of a live triggered/AUTO window.
        /// The same key must be passed for all channels of that logical event.
        /// A history display is never a live publication. The key proves
        /// neither simultaneous sampling nor physical synchronization.</summary>
        public static bool TryFeedTriggeredWindow(bool live, ScopeTapProducer producer,
            object windowId, int channel, double[] chunk, ScopeChannel frontEnd)
        {
            ScopeTapRunHeader now = Current;
            return live && windowId != null && CanMutate(now, producer, true)
                && string.Equals(now.Mode, "triggered", StringComparison.Ordinal)
                && PublishChunk(now, channel, chunk, frontEnd, windowId);
        }

        /// <summary>Publish rolling data with the front-end observation made
        /// around its actual processing and the subscription epoch from
        /// before that processing. A null observation is explicitly unverified,
        /// not RAW. Legacy readers may still see data from an old subscriber;
        /// MSO refuses it and starts a new epoch after recovery.</summary>
        public static bool TryFeedObservedChunk(ScopeTapProducer producer, int channel,
            double[] chunk, ChannelFrontEndState observed, long observedSubscriptionEpoch)
        {
            ScopeTapRunHeader now = Current;
            return CanMutate(now, producer, true)
                && !string.Equals(now.Mode, "triggered", StringComparison.Ordinal)
                && PublishObservedChunk(now, channel, chunk, observed, null, observedSubscriptionEpoch);
        }

        /// <summary>Retire the MSO tail when an unverified non-empty input
        /// produced no acquired samples, in rolling or AUTO/triggered mode.
        /// The captured subscription epoch prevents an old marker from
        /// invalidating a successor. No samples or wire gaps are added.</summary>
        public static bool TryMarkFrontEndUnverified(ScopeTapProducer producer, int channel, long observedSubscriptionEpoch)
        {
            ScopeTapRunHeader now = Current;
            return CanMutate(now, producer, true)
                && channel >= 0 && channel < _channels.Length
                && _channels[channel].MarkFrontEndUnverifiedStamped(now, observedSubscriptionEpoch);
        }

        /// <summary>Publish a triggered member with the observation captured
        /// while that member was processed, not a later UI snapshot. The
        /// subscription epoch also belongs to capture time. Null is unverified;
        /// the event key is logical, not a physical time anchor.</summary>
        public static bool TryFeedObservedTriggeredWindow(bool live, ScopeTapProducer producer,
            object windowId, int channel, double[] chunk, ChannelFrontEndState observed, long observedSubscriptionEpoch)
        {
            ScopeTapRunHeader now = Current;
            return live && windowId != null && CanMutate(now, producer, true)
                && string.Equals(now.Mode, "triggered", StringComparison.Ordinal)
                && PublishObservedChunk(now, channel, chunk, observed, windowId, observedSubscriptionEpoch);
        }

        private static bool PublishChunk(ScopeTapRunHeader header, int channel,
            double[] chunk, ScopeChannel frontEnd, object windowId)
        {
            if (channel < 0 || channel >= _channels.Length || chunk == null || chunk.Length == 0)
                return false;
            ChannelFrontEndState observed = frontEnd != null
                ? frontEnd.SnapshotFrontEnd() : ChannelFrontEndState.Raw();
            // Legacy compatibility observes the subscription at feed time;
            // it does not prove a processing-time subscription identity.
            return PublishObservedChunk(header, channel, chunk, observed, windowId, null);
        }

        private static bool PublishObservedChunk(ScopeTapRunHeader header, int channel,
            double[] chunk, ChannelFrontEndState observed, object windowId, long? observedSubscriptionEpoch)
        {
            if (channel < 0 || channel >= _channels.Length || chunk == null || chunk.Length == 0)
                return false;
            return _channels[channel].CopyInStamped(chunk, header, observed, windowId, observedSubscriptionEpoch);
        }

        /// <summary>GPT-F14: the latched front-end provenance of one
        /// channel's tapped data (null before the first feed names it) —
        /// the analyzers' one honest source label.</summary>
        public static Enf.OcsFFT.Core.Signals.ChannelFrontEndState FrontEndOf(int channel)
        {
            if (channel < 0 || channel >= _channels.Length) return null;
            PlanarFftTap tap = AcquireActivePlanarFftTap(Current);
            if (tap != null)
            {
                ChannelFrontEndState planarFe = tap.FrontEndOf(channel);
                if (planarFe != null) return planarFe;
            }
            return _channels[channel].FrontEnd;
        }

        /// <summary>P1-4 (the audit's wire-hole item): the scope names a
        /// channel's wire hole — the output-grid samples missing between
        /// the last fed chunk and the next. Called BEFORE the post-gap
        /// chunk is fed; the readers' boundary metadata, never a parallel
        /// data path (the mirror opens an epoch on the same jump — one
        /// law, one verdict).</summary>
        public static void NoteGap(int channel, long missingSamples)
        {
            ScopeTapRunHeader now = Current;
            if (!CanMutate(now, null, false) || channel < 0 || channel >= _channels.Length) return;
            _channels[channel].NoteGapStamped(missingSamples, now);
        }

        /// <summary>Mark a real, observed hole only on the owner's live ring.</summary>
        public static bool TryNoteGap(ScopeTapProducer producer, int channel, long missingSamples)
        {
            ScopeTapRunHeader now = Current;
            return CanMutate(now, producer, true) && channel >= 0 && channel < _channels.Length
                && _channels[channel].NoteGapStamped(missingSamples, now);
        }

        // ---- R282q (his «اگر اف اف تی فعال بود ... همون فرکانسی که اینجا
        // نشون میده رو کنار خودش بذاره»): the FFT's own tone verdict,
        // published by the analyzer on every LIVE analysis. The scope's
        // quick-measure chip + measurements row carry it BESIDE the
        // edge-counter's own number — two engines, two numbers, never
        // confused. A stale report (the FFT stopped, an offline file) ages
        // out by its timestamp; only a LIVE run publishes.

        private const int MaxSpectrumPeakChannels = 8;
        private static readonly long[] _spectrumPeakAtByCh = new long[MaxSpectrumPeakChannels];
        private static readonly double[] _spectrumPeakHzByCh = new double[MaxSpectrumPeakChannels];

        /// <summary>The analyzer publishes its tone frequency (the
        /// lobe-fit/interpolated fundamental) for the tapped channel.</summary>
        public static void ReportSpectrumPeak(int channel, double fundamentalHz)
        {
            if (channel < 0 || channel >= MaxSpectrumPeakChannels || !(fundamentalHz > 0)) return;
            _spectrumPeakHzByCh[channel] = fundamentalHz;
            System.Threading.Interlocked.MemoryBarrier();
            System.Threading.Interlocked.Exchange(ref _spectrumPeakAtByCh[channel],
                System.Diagnostics.Stopwatch.GetTimestamp());
        }

        /// <summary>Clear a channel's live FFT tone readout (or all channels when channel &lt; 0).</summary>
        public static void ClearSpectrumPeak(int channel = -1)
        {
            if (channel < 0)
            {
                for (int i = 0; i < MaxSpectrumPeakChannels; i++)
                {
                    _spectrumPeakHzByCh[i] = 0.0;
                    System.Threading.Interlocked.Exchange(ref _spectrumPeakAtByCh[i], 0L);
                }
                return;
            }
            if (channel >= MaxSpectrumPeakChannels) return;
            _spectrumPeakHzByCh[channel] = 0.0;
            System.Threading.Interlocked.Exchange(ref _spectrumPeakAtByCh[channel], 0L);
        }

        /// <summary>The analyzer's last LIVE tone for this channel, or 0
        /// when none is fresh (older than maxAgeSeconds — the FFT window
        /// stopped, went offline, or is analysing another channel).</summary>
        public static double SpectrumPeakHz(int channel, double maxAgeSeconds)
        {
            if (channel < 0 || channel >= MaxSpectrumPeakChannels) return 0;
            long at = System.Threading.Interlocked.Read(ref _spectrumPeakAtByCh[channel]);
            if (at == 0) return 0;
            double age = (System.Diagnostics.Stopwatch.GetTimestamp() - at)
                / (double)System.Diagnostics.Stopwatch.Frequency;
            if (age < 0 || age > maxAgeSeconds) return 0;
            return _spectrumPeakHzByCh[channel];
        }

        // ---- R282s (his «یه هشداری داده بشه ... که الان ورودی جدید
        // اومده»): the AWG's RUNNING upload announces itself on the scope.
        // The meters and the FFT see the new tone the moment it arrives;
        // now the human is TOLD the pin changed (and the trace follows
        // from the right edge by the rolling law — the old screen still
        // holds the OLD signal for one window-width, physics not lag).

        private static long _awgLiveSeq;      // Interlocked: the report's identity
        private static long _awgLiveAt;
        private static int _awgLiveChannel = -1;
        private static double _awgLiveHz;
        private static bool _awgLiveExact;

        /// <summary>The waveform editor calls this when the board's own
        /// echo says the new table is RUNNING (channel 0 = DAC A/PA4,
        /// 1 = DAC B/PA5).</summary>
        public static void ReportAwgLive(int channel, double foutHz, bool exact)
        {
            if (channel < 0 || channel > 1 || !(foutHz > 0)) return;
            _awgLiveChannel = channel;
            _awgLiveHz = foutHz;
            _awgLiveExact = exact;
            System.Threading.Interlocked.MemoryBarrier();
            System.Threading.Interlocked.Exchange(ref _awgLiveAt,
                System.Diagnostics.Stopwatch.GetTimestamp());
            System.Threading.Interlocked.Increment(ref _awgLiveSeq);
        }

        /// <summary>The freshest AWG report (within maxAgeSeconds), with
        /// its sequence number — the scope announces each report ONCE by
        /// comparing the seq.</summary>
        public static bool TryGetAwgLive(out int channel, out double foutHz,
            out bool exact, out long seq, double maxAgeSeconds)
        {
            channel = -1; foutHz = 0.0; exact = false; seq = 0;
            long at = System.Threading.Interlocked.Read(ref _awgLiveAt);
            if (at == 0) return false;
            double age = (System.Diagnostics.Stopwatch.GetTimestamp() - at)
                / (double)System.Diagnostics.Stopwatch.Frequency;
            if (age < 0 || age > maxAgeSeconds) return false;
            channel = _awgLiveChannel;
            foutHz = _awgLiveHz;
            exact = _awgLiveExact;
            seq = System.Threading.Interlocked.Read(ref _awgLiveSeq);
            return true;
        }

        /// <summary>LX-21/22: Live assistant command bus so user-approved
        /// ProposedActions from LabExpansionHubWindow apply directly to an
        /// open OscilloscopeWindow. Handlers return true when the action
        /// was actually accepted and routed.</summary>
        public static event Func<Enf.OcsFFT.Core.Assistant.ProposedAction, bool> AssistantActionRequested;

        public static int DispatchAssistantAction(Enf.OcsFFT.Core.Assistant.ProposedAction action)
        {
            if (action == null || action.RejectedBySafety) return 0;
            Func<Enf.OcsFFT.Core.Assistant.ProposedAction, bool> handler = AssistantActionRequested;
            if (handler == null) return 0;
            int delivered = 0;
            Delegate[] list = handler.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    if (((Func<Enf.OcsFFT.Core.Assistant.ProposedAction, bool>)list[i])(action))
                        delivered++;
                }
                catch { }
            }
            return delivered;
        }

        // ==================================================================
        // Integrated Scope Live FFT Configuration & Snapshot Bus
        // ------------------------------------------------------------------
        // Enables OscilloscopeWindow (dedicated right-dock FFT tab) and
        // FftAnalyzerWindow to share one real-time FFT configuration,
        // compute-without-render toggle, and per-channel (CH1 & CH2 & CH3)
        // live spectral metric snapshots with zero unnecessary UI overhead.
        // ==================================================================

        public sealed class LiveFftConfig
        {
            public bool Enabled;
            public bool RenderCharts = false;
            public bool ComputeCh1 = true;
            public bool ComputeCh2 = true;
            public bool ComputeCh3 = true;
            public Enf.OcsFFT.Core.Fft.WindowKind Window = Enf.OcsFFT.Core.Fft.WindowKind.Hann;
            public int BlockSize = 4096;
            public Enf.OcsFFT.Core.Fft.InterpolationMethod Interpolation =
                Enf.OcsFFT.Core.Fft.InterpolationMethod.WindowMatched;
            public bool RemoveDc;
            public bool Detrend;
            public double KaiserBeta = 8.6;
            public double GaussianSigma = 0.5;
            public int ActiveChannel;
            public int SpanMode; // 0 = FitSignal, 1 = Full, 2 = Manual
            public double SpanFromHz;
            public double SpanToHz = 5000.0;
            public long Version;
            public string LastUpdatedBy = "";

            public LiveFftConfig Clone()
            {
                return new LiveFftConfig
                {
                    Enabled = Enabled,
                    RenderCharts = RenderCharts,
                    ComputeCh1 = ComputeCh1,
                    ComputeCh2 = ComputeCh2,
                    ComputeCh3 = ComputeCh3,
                    Window = Window,
                    BlockSize = BlockSize,
                    Interpolation = Interpolation,
                    RemoveDc = RemoveDc,
                    Detrend = Detrend,
                    KaiserBeta = KaiserBeta,
                    GaussianSigma = GaussianSigma,
                    ActiveChannel = ActiveChannel,
                    SpanMode = SpanMode,
                    SpanFromHz = SpanFromHz,
                    SpanToHz = SpanToHz,
                    Version = Version,
                    LastUpdatedBy = LastUpdatedBy
                };
            }
        }

        public sealed class LiveFftChannelSnapshot
        {
            public int Channel;
            public bool Valid;
            public double SampleRateHz;
            public int BlockLength;
            public double BinWidthHz;
            public Enf.OcsFFT.Core.Fft.WindowKind Window;
            public double FundamentalHz;
            public double FundamentalDb;
            public double FundamentalAmplitudeV;
            public double ThdPercent;
            public double SnrDb;
            public double SinadDb;
            public double Enob;
            public double SfdrDb;
            public double NoiseFloorDb;
            public double DcOffsetV;
            public double RmsV;
            public double[] SpectrumDb;
            public long Sequence;
            public long TimestampTicks;
            public string StatusNote;
            // Set only by the guarded publisher. A queued UI notification
            // must never present a result from a retired run or FFT config.
            public long RunId;
            public long ConfigVersion;
            // The unit belongs to the accepted run header, not the UI's
            // mutable channel configuration at a later worker callback.
            public string Unit;
            internal object FeedEpoch;
            // Null for legacy/API publishers with no channel snapshot stamp.
            internal long? MeasurementEpoch;
            internal long SubscriptionEpoch;
            internal bool FromPlanar;
            internal long PlanarEpochToken;
        }

        private static readonly object _liveFftGate = new object();
        private static LiveFftConfig _liveFftConfig = new LiveFftConfig();
        private static readonly LiveFftChannelSnapshot[] _liveFftSnapshots = new LiveFftChannelSnapshot[3];

        public static event Action<LiveFftConfig> LiveFftConfigChanged;
        public static event Action<int, LiveFftChannelSnapshot> LiveFftResultPublished;

        public static LiveFftConfig GetLiveFftConfig()
        {
            lock (_liveFftGate)
            {
                return _liveFftConfig.Clone();
            }
        }

        public static LiveFftConfig UpdateLiveFftConfig(
            Func<LiveFftConfig, LiveFftConfig> updater, string source)
        {
            if (updater == null) return GetLiveFftConfig();
            LiveFftConfig next;
            lock (_liveFftGate)
            {
                LiveFftConfig copy = _liveFftConfig.Clone();
                next = updater(copy) ?? copy;
                next.Version = _liveFftConfig.Version + 1;
                next.LastUpdatedBy = source ?? "";
                _liveFftConfig = next.Clone();
            }
            Action<LiveFftConfig> handlers = LiveFftConfigChanged;
            if (handlers != null)
            {
                Delegate[] list = handlers.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    try { ((Action<LiveFftConfig>)list[i])(next.Clone()); }
                    catch { }
                }
            }
            return next;
        }

        /// <summary>Accept only the FFT task launched for this exact run
        /// header and configuration. The config gate serializes publication
        /// with UI edits; the getter also filters a concurrent RunStarted
        /// after the check (RunStarted does not hold this gate).</summary>
        public static bool PublishLiveFftSnapshot(int channel, LiveFftChannelSnapshot snapshot,
            ScopeTapRunHeader owner, long configVersion)
        {
            return PublishLiveFftSnapshotCore(channel, snapshot, owner, configVersion, null, 0);
        }

        internal static bool PublishLiveFftSnapshot(int channel, LiveFftChannelSnapshot snapshot,
            ScopeTapRunHeader owner, long configVersion, long measurementEpoch, long subscriptionEpoch)
        {
            return PublishLiveFftSnapshotCore(channel, snapshot, owner, configVersion,
                measurementEpoch, subscriptionEpoch, false, 0L);
        }

        internal static bool PublishLiveFftSnapshotPlanar(int channel, LiveFftChannelSnapshot snapshot,
            ScopeTapRunHeader owner, long configVersion, long planarEpochToken, long subscriptionEpoch)
        {
            return PublishLiveFftSnapshotCore(channel, snapshot, owner, configVersion,
                null, subscriptionEpoch, true, planarEpochToken);
        }

        private static bool PublishLiveFftSnapshotCore(int channel, LiveFftChannelSnapshot snapshot,
            ScopeTapRunHeader owner, long configVersion, long? measurementEpoch, long subscriptionEpoch,
            bool fromPlanar = false, long planarEpochToken = 0L)
        {
            if (channel < 0 || channel >= _liveFftSnapshots.Length || snapshot == null
                || owner == null || owner.RunId <= 0 || channel >= owner.Channels) return false;
            lock (_liveFftGate)
            {
                bool compute = channel == 0 ? _liveFftConfig.ComputeCh1 : channel == 1 ? _liveFftConfig.ComputeCh2 : _liveFftConfig.ComputeCh3;
                if (!_liveFftConfig.Enabled || _liveFftConfig.Version != configVersion
                    || !compute
                    || !object.ReferenceEquals(Current, owner)) return false;
                if (fromPlanar)
                {
                    PlanarFftTap tap = AcquireActivePlanarFftTap(owner);
                    if (tap == null || subscriptionEpoch != MsoSubscriptionEpoch
                        || !tap.IsEpochCurrent(channel, planarEpochToken)) return false;
                    snapshot.FromPlanar = true;
                    snapshot.PlanarEpochToken = planarEpochToken;
                    snapshot.MeasurementEpoch = null;
                    snapshot.SubscriptionEpoch = subscriptionEpoch;
                }
                else
                {
                    if (measurementEpoch.HasValue && (subscriptionEpoch != MsoSubscriptionEpoch
                        || !_channels[channel].IsMeasurementEpochCurrent(measurementEpoch.Value))) return false;
                    snapshot.FromPlanar = false;
                    snapshot.PlanarEpochToken = 0L;
                    snapshot.MeasurementEpoch = measurementEpoch;
                    snapshot.SubscriptionEpoch = subscriptionEpoch;
                }
                snapshot.RunId = owner.RunId;
                snapshot.ConfigVersion = configVersion;
                snapshot.FeedEpoch = owner.MsoFeedEpoch;
                snapshot.Unit = owner.UnitOf(channel);
                _liveFftSnapshots[channel] = snapshot;
            }
            if (snapshot.Valid && snapshot.FundamentalHz > 0
                && object.ReferenceEquals(GetLiveFftSnapshot(channel), snapshot))
            {
                ReportSpectrumPeak(channel, snapshot.FundamentalHz);
            }
            Action<int, LiveFftChannelSnapshot> handlers = LiveFftResultPublished;
            if (handlers != null)
            {
                Delegate[] list = handlers.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    try { ((Action<int, LiveFftChannelSnapshot>)list[i])(channel, snapshot); }
                    catch { }
                }
            }
            return true;
        }

        public static LiveFftChannelSnapshot GetLiveFftSnapshot(int channel)
        {
            if (channel < 0 || channel >= _liveFftSnapshots.Length) return null;
            lock (_liveFftGate)
            {
                LiveFftChannelSnapshot snapshot = _liveFftSnapshots[channel];
                ScopeTapRunHeader now = Current;
                if (snapshot == null || !_liveFftConfig.Enabled
                    || snapshot.ConfigVersion != _liveFftConfig.Version
                    || now == null || snapshot.RunId != now.RunId
                    || !object.ReferenceEquals(snapshot.FeedEpoch, now.MsoFeedEpoch))
                    return null;
                if (snapshot.FromPlanar)
                {
                    if (snapshot.SubscriptionEpoch != MsoSubscriptionEpoch) return null;
                    PlanarFftTap tap = AcquireActivePlanarFftTap(now);
                    if (tap != null && !tap.IsEpochCurrent(channel, snapshot.PlanarEpochToken)) return null;
                    return snapshot;
                }
                return (!snapshot.MeasurementEpoch.HasValue
                        || (snapshot.SubscriptionEpoch == MsoSubscriptionEpoch
                            && _channels[channel].IsMeasurementEpochCurrent(snapshot.MeasurementEpoch.Value)))
                    ? snapshot : null;
            }
        }

        public static void ClearLiveFftSnapshots()
        {
            lock (_liveFftGate)
            {
                for (int i = 0; i < _liveFftSnapshots.Length; i++)
                    _liveFftSnapshots[i] = null;
            }
        }
    }
}
