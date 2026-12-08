// =====================================================================
// ENF OcsFFT — Core / Acquisition / EpochBoundary.cs
// ---------------------------------------------------------------------------
// Report remediation (Phase 5, §5.2): a first-class, typed marker for the
// points on the shared 64-bit planar timeline G where continuity is KNOWN to
// have broken. GapLedger records the missing INTERVALS; the epoch ledger
// records the BOUNDARY EVENTS (where a new epoch begins) with the cause,
// so a consumer reasoning about "which epoch does this sample belong to"
// does not have to re-derive causes from raw gap counts.
//
// Properties:
//   * Immutable snapshots, bounded retention (oldest dropped, never faults),
//     the same saturation law as GapLedger. Retention never throws.
//   * An epoch boundary is advisory provenance: it NEVER invents, reorders
//     or fills samples. Metrology over a window containing a boundary is
//     partial-window metrology (see MetricPresentation / ChannelValueStatus),
//     never a fabricated complete-window read.
// =====================================================================
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Why the acquisition timeline broke at this point. Values are
    /// stable; new causes are appended, never renumbered.</summary>
    public enum EpochBoundaryReason : byte
    {
        None = 0,
        /// <summary>A dseq hole reached the store (samples between two
        /// accepted frames are missing). Wire-side evidence, not analog.</summary>
        WireGap = 1,
        /// <summary>The board's sample rate changed and the store accepted
        /// the new clock; one epoch cannot mix two clock domains.</summary>
        RateTransition = 2,
        /// <summary>The calibration/linear-map or rail-code interpretation
        /// changed; older retained bytes are not one provenance with newer.</summary>
        CalibrationTransition = 3,
        /// <summary>Frames arrived whose clock domain was rejected while a
        /// run was live but the underlying discontinuity already existed in
        /// the stream (reserved; recorded by the owning layer when known).</summary>
        ClockDomainReject = 4,
        /// <summary>GapLedger saturation evicted the oldest interval(s); the
        /// exact start of the loss is no longer exactly known.</summary>
        GapLedgerSaturation = 5,
        /// <summary>The replay worker abandoned recovery for a missing dseq;
        /// everything after the hole is a new epoch for metrology.</summary>
        ReplayAbandoned = 6
    }

    /// <summary>One boundary event: a new epoch begins at index G.</summary>
    public readonly struct EpochBoundary
    {
        public readonly long G;
        public readonly EpochBoundaryReason Reason;
        /// <summary>Short invariant-culture detail tag (never user free text). May be null/empty.</summary>
        public readonly string Detail;

        public EpochBoundary(long g, EpochBoundaryReason reason, string detail)
        {
            G = g;
            Reason = reason;
            Detail = detail;
        }
    }

    /// <summary>Immutable point-in-time copy of the bounded boundary ledger.</summary>
    public sealed class EpochBoundarySnapshot
    {
        internal static readonly EpochBoundarySnapshot Empty =
            new EpochBoundarySnapshot(new EpochBoundary[0], 0L, 0L);

        private readonly EpochBoundary[] _boundaries;
        public readonly long TotalRecorded;
        public readonly long DroppedOldest;

        internal EpochBoundarySnapshot(EpochBoundary[] boundaries, long totalRecorded, long droppedOldest)
        {
            _boundaries = boundaries ?? new EpochBoundary[0];
            TotalRecorded = totalRecorded;
            DroppedOldest = droppedOldest;
        }

        public int Count { get { return _boundaries.Length; } }
        public EpochBoundary this[int index] { get { return _boundaries[index]; } }

        /// <summary>True when any boundary lies inside the inclusive index span [g0, g1].</summary>
        public bool IntersectsInclusive(long g0, long g1)
        {
            if (g1 < g0 || _boundaries.Length == 0) return false;
            for (int i = 0; i < _boundaries.Length; i++)
            {
                long g = _boundaries[i].G;
                if (g >= g0 && g <= g1) return true;
                if (g > g1) break;
            }
            return false;
        }
    }

    /// <summary>Bounded, thread-safe ledger of epoch boundaries. Saturation
    /// drops the OLDEST boundary and is counted, never thrown.</summary>
    public sealed class EpochBoundaryLedger
    {
        public const int MaxRetainedBoundaries = 512;

        private readonly object _gate = new object();
        private readonly List<EpochBoundary> _boundaries = new List<EpochBoundary>();
        private long _totalRecorded;
        private long _droppedOldest;

        public long TotalRecorded { get { lock (_gate) { return _totalRecorded; } } }
        public long DroppedOldest { get { lock (_gate) { return _droppedOldest; } } }
        public int RetainedCount { get { lock (_gate) { return _boundaries.Count; } } }

        public void Reset()
        {
            lock (_gate)
            {
                _boundaries.Clear();
                _totalRecorded = 0L;
                _droppedOldest = 0L;
            }
        }

        public void Record(long g, EpochBoundaryReason reason, string detail)
        {
            lock (_gate)
            {
                if (_totalRecorded < long.MaxValue) _totalRecorded++;
                if (_boundaries.Count >= MaxRetainedBoundaries)
                {
                    _boundaries.RemoveAt(0);
                    if (_droppedOldest < long.MaxValue) _droppedOldest++;
                }
                _boundaries.Add(new EpochBoundary(g, reason, detail));
            }
        }

        /// <summary>Retire boundaries before firstValidG (the window they
        /// describe is no longer retained).</summary>
        public void PruneBefore(long firstValidG)
        {
            lock (_gate)
            {
                int remove = 0;
                while (remove < _boundaries.Count && _boundaries[remove].G < firstValidG) remove++;
                if (remove > 0) _boundaries.RemoveRange(0, remove);
            }
        }

        public EpochBoundarySnapshot GetSnapshot()
        {
            lock (_gate)
            {
                if (_boundaries.Count == 0)
                    return new EpochBoundarySnapshot(new EpochBoundary[0], _totalRecorded, _droppedOldest);
                return new EpochBoundarySnapshot(_boundaries.ToArray(), _totalRecorded, _droppedOldest);
            }
        }
    }
}
