// =====================================================================
// ENF OcsFFT — Core / Diagnostics / ScopeDiag.cs
// ---------------------------------------------------------------------------
// R282at-B22 (his order: «یک سیستم دیبای محور روش پیاده کنیم بفهمیم کراش
// کجاست ... یک دیباگ حرفی روی تک تک نقاطش پیاده بکن که در ران‌تایم معلوم
// بشه و خروجی رو لاگ بگیره کاملاً که کی کجا چه مقدار چی بوده» — the
// runtime diagnostics hub, under a debug OPTION that stays on across
// restarts). HIS TWO SPOTLIGHTS ride first class: (1) the array sites —
// where buffers fill, empty, resize, get sized; (2) the shared-state
// sites — where parallel threads touch one thing. The design laws:
//
//   - OFF costs ONE volatile read per mark (the hot paths never pay).
//   - The ring is PREALLOCATED on enable — marking allocates NOTHING
//     (a diagnostics system that pressures the GC would change the
//     very timings it watches; the R251c zero-alloc law, ported).
//   - Lock-free writes: each mark takes a unique slot by Interlocked
//     increment; the newest ~262k events (several minutes at the
//     heaviest rates) are always in the ring. A concurrent dump may
//     see one half-written entry — accepted for diagnostics, noted.
//   - The SILENT death case is the whole point: a native death gives
//     no chance to flush, so the census flushes the interval summary
//     every second while enabled — the LOG itself carries the trail
//     up to the moment of death, and FaultDump carries the fine grain
//     on every fault our catch laws (B21) or the UI/domain handlers
//     ever see.
//   - Payloads are NUMBERS (site ids + three longs + thread) — «چه
//     مقدار چی بوده» exactly: capacities, counts, indices, offsets.
//     Names live in one table; the dump decodes.
// =====================================================================

using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core
{
    /// <summary>The runtime diagnostics hub — R282at-B22. One static ring
    /// every thread can mark; the census summarizes, the fault paths dump.
    /// Sites are the suspicious spots his order named: array fill/empty/
    /// resize, and cross-thread shared state.</summary>
    public static class ScopeDiag
    {
        // ---- the sites (one table; the dump decodes) --------------------
        public const int SiteStagingGrow = 1;      // a=oldCap b=newCap c=buffered   (the array-growth king)
        public const int SiteStagingFallback = 2;  // a=askedCap b=heldCap c=dropped (the B21 OOM fallback)
        public const int SiteMirrorRestart = 3;    // a=line b=ringCap c=total       (the ring realloc)
        public const int SiteEpochOpen = 4;        // a=line b=epochCount c=gridTotal (a hole/rate change opened an epoch)
        public const int SiteEpochBackward = 5;    // a=line b=dropCount c=-1        (the anti-backward guard fired)
        public const int SitePruneEvict = 6;       // a=line b=dropped c=epochCount  (the force-evict moved the window)
        public const int SiteMirrorGrow = 7;       // a=line b=oldCap c=newCap       (the retention grow)
        public const int SiteExactSlice = 8;       // a=ch b=count c=want            (a hole partial paid its trim)
        public const int SiteRenderAppend = 9;     // a=line b=points c=buckets      (the rewrite census)
        public const int SiteStreamStart = 10;     // a=fifoCap b=renderCap c=kept?  (Begin/Restart — 1 kept, 0 fresh)
        public const int SiteDrainPublish = 11;    // a=displayMode b=visibleBits c=vdiv0x1000 (the UI->worker snapshot swap)
        public const int SiteDrainTick = 12;       // a=gen b=budget c=progressBits  (the worker's own heartbeat)
        public const int SiteGateHold = 13;        // a=line b=holdUs c=side (1 feed 2 render 3 overview)
        public const int SiteKnob = 14;            // a=rung b=windowSamples c=mirrorTarget (the s/div step)
        public const int SiteOverviewRead = 15;    // a=line b=gridTotal c=mirrorStart (the B22 gated overview)
        public const int SiteWireAnchor = 16;      // a=ch b=trueStart c=naiveStart  (the F1 gap-anchor fix's own meter: the two differ by the hole)
        public const int SiteCount = 17;

        private static readonly string[] SiteNames = new string[]
        {
            "?", "staging-grow", "staging-fallback", "mirror-restart", "epoch-open",
            "epoch-backward", "prune-evict", "mirror-grow", "exact-slice", "render-append",
            "stream-start", "drain-publish", "drain-tick", "gate-hold", "knob",
            "overview-read", "wire-anchor"
        };

        // ---- the ring ----------------------------------------------------
        private const int RingCapacity = 1 << 18;   // 262,144 entries ~ 10 MB, minutes of history
        private struct Entry
        {
            public long Ts;        // Stopwatch ticks at the mark
            public int Site;
            public int Thread;     // managed thread id (1 = the UI thread)
            public long A, B, C;
        }
        private static Entry[] _ring;
        private static long _head;          // monotonic mark count (the newest wins on wrap)
        private static long _enableTs;
        private static readonly long[] _siteTotals = new long[SiteCount];
        private static readonly long[] _siteSnapshot = new long[SiteCount];   // IntervalSummary's baseline
    private static int _gcBase0, _gcBase1, _gcBase2;   // R282at-B23: the census's GC deltas — the V4 watchdog idea transmuted into its one honest kernel (the METER, never the collector)
        private static bool _dumping;

        /// <summary>The master gate — ONE volatile read per mark when off.
        /// The UI toggle owns this; the marker file beside the exe restores
        /// it at startup (his law: the option STAYS ON across restarts).</summary>
        public static volatile bool Enabled;

        /// <summary>Arm the hub: allocate the ring (once), reset the
        /// counters, name the start. Safe to call repeatedly.</summary>
        public static void Enable()
        {
            if (_ring == null)
            {
                _ring = new Entry[RingCapacity];
            }
            _head = 0;
            _enableTs = Stopwatch.GetTimestamp();
            for (int i = 0; i < SiteCount; i++) { _siteTotals[i] = 0; _siteSnapshot[i] = 0; }
            _gcBase0 = GC.CollectionCount(0);   // R282at-B23: the GC meter's baseline
            _gcBase1 = GC.CollectionCount(1);
            _gcBase2 = GC.CollectionCount(2);
            Enabled = true;
            Log.Info("ScopeDiag — ARMED (R282at-B22: the runtime trace; the census carries "
                + "diag= every second, every fault dumps the ring's tail)");
        }

        public static void Disable()
        {
            Enabled = false;
            Log.Info("ScopeDiag — disarmed");
        }

        /// <summary>One mark. Lock-free, allocation-free; the site payload
        /// is three longs — capacities, counts, indices, offsets. Callers
        /// gate with `if (ScopeDiag.Enabled)` so OFF costs one volatile
        /// read and the JIT folds the call away.</summary>
        public static void Mark(int site, long a, long b, long c)
        {
            Entry[] ring = _ring;
            if (ring == null) return;
            long slot = Interlocked.Increment(ref _head) - 1;
            Entry e;
            e.Ts = Stopwatch.GetTimestamp();
            e.Site = site;
            e.Thread = Environment.CurrentManagedThreadId;
            e.A = a; e.B = b; e.C = c;
            ring[(int)(slot & (RingCapacity - 1))] = e;
            if (site >= 0 && site < SiteCount) Interlocked.Increment(ref _siteTotals[site]);
        }

        /// <summary>The census's per-second line: the interval's mark total
        /// and its busiest sites (the trail a silent native death leaves in
        /// the LOG itself — the whole point of the flush).</summary>
        public static string IntervalSummary()
        {
            long total = 0, worst1 = 0, worst2 = 0, worst3 = 0;
            int s1 = 0, s2 = 0, s3 = 0;
            for (int i = 1; i < SiteCount; i++)
            {
                long delta = Interlocked.Read(ref _siteTotals[i]) - _siteSnapshot[i];
                _siteSnapshot[i] += delta;
                total += delta;
                if (delta > worst1) { worst3 = worst2; s3 = s2; worst2 = worst1; s2 = s1; worst1 = delta; s1 = i; }
                else if (delta > worst2) { worst3 = worst2; s3 = s2; worst2 = delta; s2 = i; }
                else if (delta > worst3) { worst3 = delta; s3 = i; }
            }
            // R282at-B23 (his own law — every doubted parameter on the line):
            // the interval's GC collection deltas, gen0/gen1/gen2. A silent
            // death inside a Gen2 storm shows HERE even when no watched site
            // fired — so a GC-only second prints its line too (total == 0
            // with collections is itself evidence, not silence).
            int d0 = GC.CollectionCount(0) - _gcBase0; _gcBase0 += d0;
            int d1 = GC.CollectionCount(1) - _gcBase1; _gcBase1 += d1;
            int d2 = GC.CollectionCount(2) - _gcBase2; _gcBase2 += d2;
            if (total == 0 && d0 == 0 && d1 == 0 && d2 == 0) return null;
            StringBuilder sb = new StringBuilder(64);
            sb.Append("diag=").Append(total.ToString(CultureInfo.InvariantCulture));
            if (worst1 > 0) sb.Append(' ').Append(SiteNames[s1]).Append('=').Append(worst1);
            if (worst2 > 0) sb.Append(' ').Append(SiteNames[s2]).Append('=').Append(worst2);
            if (worst3 > 0) sb.Append(' ').Append(SiteNames[s3]).Append('=').Append(worst3);
            sb.Append(" gc=").Append(d0.ToString(CultureInfo.InvariantCulture))
              .Append('/').Append(d1.ToString(CultureInfo.InvariantCulture))
              .Append('/').Append(d2.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>The census's one-field hookup: " diag=N top3" or "" —
        /// the per-second trail a silent native death leaves in the LOG
        /// itself.</summary>
        public static string CensusField()
        {
            if (!Enabled) return "";
            string summary = IntervalSummary();
            return string.IsNullOrEmpty(summary) ? "" : " " + summary;
        }

        /// <summary>The last n marks, oldest first, decoded.</summary>
        public static string Tail(int n)
        {
            Entry[] ring = _ring;
            if (ring == null) return "";
            long head = Interlocked.Read(ref _head);
            if (head <= 0) return "";
            if (n > RingCapacity) n = RingCapacity;
            if (n > head) n = (int)head;
            double freq = Stopwatch.Frequency;
            StringBuilder sb = new StringBuilder(n * 48);
            for (long k = head - n; k < head; k++)
            {
                Entry e = ring[(int)(k & (RingCapacity - 1))];
                double seconds = (e.Ts - _enableTs) / freq;
                sb.Append("\n  +").Append(seconds.ToString("0.000", CultureInfo.InvariantCulture))
                  .Append("s th").Append(e.Thread.ToString(CultureInfo.InvariantCulture))
                  .Append(' ').Append(e.Site >= 0 && e.Site < SiteCount ? SiteNames[e.Site] : ("site" + e.Site))
                  .Append(" a=").Append(e.A.ToString(CultureInfo.InvariantCulture))
                  .Append(" b=").Append(e.B.ToString(CultureInfo.InvariantCulture))
                  .Append(" c=").Append(e.C.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>The fault path's dump: the site totals + the ring's
        /// tail. Called by every catch the B21 laws own, the UI and domain
        /// handlers, and the orderly run stop. Reentrancy-guarded — a fault
        /// inside a dump must not recurse.</summary>
        public static void FaultDump(string reason)
        {
            if (_dumping || _ring == null) return;
            _dumping = true;
            try
            {
                long head = Interlocked.Read(ref _head);
                StringBuilder sb = new StringBuilder(256);
                sb.Append("ScopeDiag FAULT DUMP — ").Append(reason)
                  .Append(" (").Append(head.ToString(CultureInfo.InvariantCulture))
                  .Append(" marks since arm; site totals:");
                for (int i = 1; i < SiteCount; i++)
                {
                    long t = Interlocked.Read(ref _siteTotals[i]);
                    if (t > 0) sb.Append(' ').Append(SiteNames[i]).Append('=').Append(t.ToString(CultureInfo.InvariantCulture));
                }
                sb.Append(')');
                Log.Error(sb.ToString());
                if (head > 0)
                {
                    Log.Error("ScopeDiag tail (last 256, oldest first):" + Tail(256));
                }
            }
            catch (Exception) { /* the dump itself must never throw */ }
            finally { _dumping = false; }
        }
    }
}
