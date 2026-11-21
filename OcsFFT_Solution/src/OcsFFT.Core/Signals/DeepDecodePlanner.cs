// =====================================================================
// ENF OcsFFT — Core / Signals / DeepDecodePlanner.cs
// ---------------------------------------------------------------------------
// R603 — THE DEEP-RECORD DECODE PLANNER.
//
// THE BUG THIS EXISTS FOR (his report, verbatim: «بیشتر از 1 مگا سامپل دیگه
// خوب کار نمیکنه توی دیکد کردن»).
//
// LogicAnalyzerWindow.RunDecodersCore() had exactly two decode shapes and
// neither of them is a RECORD:
//
//   * Live  — _liveRecord.LatestContiguousWithGapContext(250000): the newest
//     quarter-million samples and nothing else, however deep the retention
//     record is (its budget reaches 100 GB). At 1 MS/s that is 0.25 s of
//     decode out of minutes of captured traffic — 2.5% of a 10 MSa record.
//     Everything older was simply not decoded, and the table said "rows",
//     not "rows from the last 0.25 seconds".
//   * Frozen — the WHOLE capture in ONE synchronous pass on the UI thread:
//     unbounded memory, unbounded time, no progress, no cancel.
//
// Both are the same missing idea: A RECORD IS NOT A WINDOW. A deep record
// must be decoded as a SEQUENCE of bounded windows that
//
//   1. together cover every sample exactly once — no hole, no duplicated row;
//   2. overlap enough that a protocol frame sitting on a window boundary is
//      still decoded whole, by exactly one window;
//   3. never splice two hardware bursts across a seam (that would invent an
//      edge that never happened on the wire);
//   4. stay inside a per-window sample budget so the UI thread never blocks;
//   5. say out loud which part of the record the plan actually covers.
//
// THE PLAN SHAPE. Each window is four sample indices:
//
//       Start <= OwnedStart < OwnedEnd <= End
//
//   [Start, End)            — the samples handed to the decoder.
//   [OwnedStart, OwnedEnd)  — the samples whose ROWS this window keeps.
//
//   LeadIn  = OwnedStart - Start   lets a decoder re-synchronise BEFORE it
//                                  reaches the samples it is responsible for
//                                  (a UART decoder dropped into the middle of
//                                  a byte must not emit that byte twice).
//   LeadOut = End - OwnedEnd       lets a frame that STARTS inside the owned
//                                  range FINISH inside the same window.
//
// The owned ranges tile the record exactly, so the union of the kept rows is
// the same set a single infinite-memory decode would have produced — proved
// for every frame no longer than Guard + 1 samples, against a brute
// single-pass reference, in tools/mirrors/mirror_r603_deep_decode.py.
//
// THE SECOND BUG THIS FIXES. A live ring that has wrapped has DROPPED
// samples; the absolute index of record sample 0 is DroppedSamples, not 0.
// Both the live chart (t0 = (Count - tail)/rate) and the decode offset
// ((Count - window)/rate) used Count alone, so once the budget was reached
// every timestamp was Dropped/rate seconds too early and the time axis
// stopped advancing while the stream kept running. AbsoluteBaseSample
// carries the honest base through the plan.
//
// Nothing here touches WPF, a decoder, or a device: it is arithmetic, and it
// is tested as arithmetic.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Which part of a deep record a decode pass should plan for.</summary>
    public enum DecodeScope
    {
        /// <summary>The whole record, oldest first (the complete decode).</summary>
        WholeRecord = 0,
        /// <summary>The newest windows the budget allows — the fast live view.</summary>
        NewestWindows = 1,
        /// <summary>A run of windows centred on a focus sample (the cursor).</summary>
        AroundFocus = 2
    }

    /// <summary>One bounded decode pass over a deep record.</summary>
    public sealed class DecodeWindow
    {
        public DecodeWindow(long start, long end, long ownedStart, long ownedEnd, int index)
        {
            Start = start;
            End = end;
            OwnedStart = ownedStart;
            OwnedEnd = ownedEnd;
            Index = index;
        }

        /// <summary>First sample handed to the decoder (inclusive).</summary>
        public long Start { get; private set; }
        /// <summary>One past the last sample handed to the decoder.</summary>
        public long End { get; private set; }
        /// <summary>First sample this window keeps rows for (inclusive).</summary>
        public long OwnedStart { get; private set; }
        /// <summary>One past the last sample this window keeps rows for.</summary>
        public long OwnedEnd { get; private set; }
        /// <summary>Position in the plan, 0-based.</summary>
        public int Index { get; private set; }

        /// <summary>Samples the decoder actually reads.</summary>
        public long Length { get { return End - Start; } }
        /// <summary>Re-synchronisation samples before the owned range.</summary>
        public long LeadIn { get { return OwnedStart - Start; } }
        /// <summary>Completion samples after the owned range.</summary>
        public long LeadOut { get { return End - OwnedEnd; } }
        /// <summary>Samples whose rows this window is responsible for.</summary>
        public long OwnedLength { get { return OwnedEnd - OwnedStart; } }

        /// <summary>The ownership rule: a row is kept by exactly ONE window,
        /// the one that owns the sample the row STARTS on. This is what makes
        /// the union of windowed decodes equal to a single decode.</summary>
        public bool Owns(long sample)
        {
            return sample >= OwnedStart && sample < OwnedEnd;
        }

        /// <summary>The mirror's repr, byte for byte — the goldens compare
        /// against this string so a port cannot drift quietly.</summary>
        public string Describe()
        {
            return "W(" + Start.ToString(CultureInfo.InvariantCulture)
                + "," + End.ToString(CultureInfo.InvariantCulture)
                + "|" + OwnedStart.ToString(CultureInfo.InvariantCulture)
                + "," + OwnedEnd.ToString(CultureInfo.InvariantCulture) + ")";
        }
    }

    /// <summary>The planned decode of a deep record, plus the honest account
    /// of how much of that record the plan covers.</summary>
    public sealed class DeepDecodePlan
    {
        private readonly List<DecodeWindow> _windows = new List<DecodeWindow>();

        /// <summary>The windows to decode, in record order.</summary>
        public IList<DecodeWindow> Windows { get { return _windows; } }
        /// <summary>How many windows the record needs in FULL, before the
        /// per-pass budget cut anything. Complete == (Count == TotalWindows).</summary>
        public int TotalWindows { get; internal set; }
        /// <summary>True when the plan covers the whole record.</summary>
        public bool Complete { get; internal set; }
        /// <summary>First sample the plan is responsible for.</summary>
        public long CoveredStartSample { get; internal set; }
        /// <summary>One past the last sample the plan is responsible for.</summary>
        public long CoveredEndSample { get; internal set; }
        /// <summary>Owned samples per window (budget minus both guards).</summary>
        public long Stride { get; internal set; }
        /// <summary>The guard actually used (the request, clamped).</summary>
        public long Guard { get; internal set; }
        /// <summary>The per-window sample budget actually used.</summary>
        public long MaxWindowSamples { get; internal set; }
        /// <summary>Absolute index of record sample 0 — DroppedSamples for a
        /// live ring that has wrapped, 0 for a frozen capture.</summary>
        public long AbsoluteBaseSample { get; internal set; }
        /// <summary>Total samples in the record the plan was built for.</summary>
        public long TotalSamples { get; internal set; }

        public int Count { get { return _windows.Count; } }

        /// <summary>Samples the plan will read in total. The guard duplication
        /// is the only overhead and it is linear, never quadratic.</summary>
        public long SampleWork
        {
            get
            {
                long work = 0;
                for (int i = 0; i < _windows.Count; i++) work += _windows[i].Length;
                return work;
            }
        }

        /// <summary>Samples the plan is responsible for.</summary>
        public long CoveredSamples { get { return CoveredEndSample - CoveredStartSample; } }

        /// <summary>R666 (A-PC-03): where the NEXT pass must start.
        ///
        /// <para>A budget-limited plan is not a failure, it is one PASS.
        /// The old Build selected a window slice and stopped there
        /// forever: the same first (or newest) 4,096 windows were
        /// re-decoded on every refresh and the rest of the record was
        /// never decoded at all — not slowly, not later, never. This
        /// cursor is the owned end of the last window this pass planned,
        /// so handing it back to BuildSweep continues from exactly there:
        /// successive passes cover the WHOLE record, no window twice and
        /// none skipped.</para></summary>
        public long ResumeFromSample { get; internal set; }

        /// <summary>R666 (A-PC-03): true when this pass reached the end of
        /// the record and the cursor wrapped back to the start — one full
        /// sweep of the record is complete at that moment.</summary>
        public bool SweepWrapped { get; internal set; }

        /// <summary>R666 (A-PC-03): the samples of this record NOT covered
        /// by this single pass. Zero only for a complete plan.</summary>
        public long UncoveredSamples
        {
            get
            {
                long covered = CoveredSamples;
                if (covered < 0) covered = 0;
                long rest = TotalSamples - covered;
                return rest > 0 ? rest : 0;
            }
        }

        /// <summary>The honest fraction of the record this plan decodes.</summary>
        public double CoveredFraction
        {
            get
            {
                if (TotalSamples <= 0) return 0.0;
                return (double)CoveredSamples / TotalSamples;
            }
        }

        internal void Add(DecodeWindow window) { _windows.Add(window); }

        /// <summary>Absolute sample index of a window's first sample.</summary>
        public long AbsoluteStart(DecodeWindow window)
        {
            if (window == null) throw new ArgumentNullException("window");
            return AbsoluteBaseSample + window.Start;
        }

        /// <summary>The time offset a decoder result from this window must be
        /// shifted by so its rows carry absolute record time.</summary>
        public double WindowOffsetSeconds(DecodeWindow window, double sampleRateHz)
        {
            if (window == null) throw new ArgumentNullException("window");
            if (sampleRateHz <= 0.0) return 0.0;
            return AbsoluteStart(window) / sampleRateHz;
        }

        /// <summary>The window that owns a sample, or null.</summary>
        public DecodeWindow OwnerOf(long sample)
        {
            for (int i = 0; i < _windows.Count; i++)
            {
                if (_windows[i].Owns(sample)) return _windows[i];
            }
            return null;
        }

        /// <summary>The one line the status bar prints — never "rows" when it
        /// means "rows from the last quarter second".</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append(Count.ToString("N0", CultureInfo.InvariantCulture))
              .Append(Count == 1 ? " decode window" : " decode windows")
              .Append(" \u00b7 ")
              .Append(CoveredSamples.ToString("N0", CultureInfo.InvariantCulture))
              .Append(" of ")
              .Append(TotalSamples.ToString("N0", CultureInfo.InvariantCulture))
              .Append(" samples (")
              .Append((CoveredFraction * 100.0).ToString("0.##", CultureInfo.InvariantCulture))
              .Append("%)");
            if (!Complete)
            {
                sb.Append(" \u00b7 INCOMPLETE: ")
                  .Append((TotalWindows - Count).ToString("N0", CultureInfo.InvariantCulture))
                  .Append(" more windows needed for the whole record");
            }
            return sb.ToString();
        }
    }

    /// <summary>Plans the decode of an arbitrarily deep logic record as a
    /// sequence of bounded, seam-honest, overlapping windows.</summary>
    public static class DeepDecodePlanner
    {
        /// <summary>Samples handed to a decoder in one pass: 1 Mi samples,
        /// 4 MB of lane words.
        ///
        /// <para>THE REASON FOR THIS EXACT NUMBER. With the default guard the
        /// owned stride is 917,504 samples, so ANY capture at or below
        /// 917,504 samples produces a ONE-window plan and takes the old
        /// single-pass path byte for byte. That zone deliberately contains
        /// both LogicLaws.MaxDepth (262,144 — every capture the board itself
        /// can take) and the old hard-wired 250,000-sample live cap. The
        /// windowing therefore engages exactly where he said the instrument
        /// breaks — above about one megasample — and nowhere else.</para></summary>
        public const int DefaultWindowSamples = 1 << 20;

        /// <summary>Guard samples on each side: 65,536.
        ///
        /// <para>The guard must be longer than the longest single frame, or a
        /// frame straddling a window boundary cannot be completed inside one
        /// window. 65,536 samples is 65.5 ms at 1 MS/s and 6.55 ms at the
        /// 10 MS/s ceiling — longer than a 300-baud UART character at 1 MS/s
        /// and far longer than any clocked frame on this bench. Frames that
        /// still reach it are COUNTED and named in a warning, never dropped
        /// silently. The cost is 2*guard per boundary: 13.1% duplicated reads
        /// on a 10 MSa record, measured.</para></summary>
        public const int DefaultGuardSamples = 1 << 16;

        /// <summary>Windows a single interactive pass will plan by default:
        /// 4096 x 917,504 owned samples = 3.76 Gsamples, past the 10 GB
        /// budget's own sample ceiling.</summary>
        public const int DefaultMaxWindows = 4096;

        /// <summary>A guard wider than half the budget would leave no room to
        /// advance. The planner CLAMPS it and reports the clamp in the plan —
        /// it never silently keeps a guard it cannot honour.</summary>
        public static long ClampGuard(long maxWindow, long guard)
        {
            if (maxWindow < 1) maxWindow = 1;
            if (guard < 0) guard = 0;
            long limit = (maxWindow - 1) / 2;
            if (guard > limit) guard = limit;
            return guard;
        }

        /// <summary>Seams are sample indices strictly inside (0, total): the
        /// first sample of a new hardware burst. Out-of-range values are
        /// ignored, duplicates collapse, the result is sorted ascending — so
        /// the caller cannot hand the planner a shape it mis-reads.</summary>
        public static long[] NormaliseSeams(long total, long[] seams)
        {
            if (seams == null || seams.Length == 0) return new long[0];
            var kept = new List<long>(seams.Length);
            for (int i = 0; i < seams.Length; i++)
            {
                long s = seams[i];
                if (s <= 0 || s >= total) continue;
                kept.Add(s);
            }
            if (kept.Count == 0) return new long[0];
            kept.Sort();
            var dedup = new List<long>(kept.Count);
            long prev = -1;
            for (int i = 0; i < kept.Count; i++)
            {
                if (kept[i] == prev) continue;
                dedup.Add(kept[i]);
                prev = kept[i];
            }
            return dedup.ToArray();
        }

        /// <summary>LogicCapture.SegmentStarts / LiveRecord burst starts are
        /// int arrays; widen them without losing a value.</summary>
        public static long[] Widen(int[] seams)
        {
            if (seams == null) return new long[0];
            var wide = new long[seams.Length];
            for (int i = 0; i < seams.Length; i++) wide[i] = seams[i];
            return wide;
        }

        /// <summary>Every window of the record, before any scope or budget
        /// selection. Exposed so a caller can ask "how big is the job?".</summary>
        public static List<DecodeWindow> PlanAll(long total, long maxWindow, long guard,
            long[] seams, out long stride)
        {
            var windows = new List<DecodeWindow>();
            if (maxWindow < 1) maxWindow = 1;
            long g = ClampGuard(maxWindow, guard);
            stride = maxWindow - 2 * g;
            if (stride < 1) stride = 1;
            if (total <= 0) return windows;

            long[] walls = NormaliseSeams(total, seams);
            var bounds = new List<long>(walls.Length + 2);
            bounds.Add(0);
            for (int i = 0; i < walls.Length; i++) bounds.Add(walls[i]);
            bounds.Add(total);

            int index = 0;
            for (int b = 0; b + 1 < bounds.Count; b++)
            {
                long segStart = bounds[b];
                long segEnd = bounds[b + 1];
                long ownedStart = segStart;
                while (ownedStart < segEnd)
                {
                    long ownedEnd = ownedStart + stride;
                    if (ownedEnd > segEnd) ownedEnd = segEnd;
                    long start = ownedStart - g;
                    if (start < segStart) start = segStart;
                    long end = ownedEnd + g;
                    if (end > segEnd) end = segEnd;
                    windows.Add(new DecodeWindow(start, end, ownedStart, ownedEnd, index));
                    index++;
                    ownedStart = ownedEnd;
                }
            }
            return windows;
        }

        /// <summary>The contiguous run of windows the budget allows. A decode
        /// table must never be a lace of disconnected islands, so the budget
        /// always keeps a RUN, never a sample of windows.</summary>
        internal static int SelectFirst(List<DecodeWindow> windows, DecodeScope scope,
            int maxWindows, long focusSample, out int take)
        {
            int n = windows.Count;
            take = 0;
            if (n == 0) return 0;
            if (maxWindows < 1) maxWindows = 1;
            take = maxWindows < n ? maxWindows : n;
            int first;
            if (scope == DecodeScope.NewestWindows)
            {
                first = n - take;
            }
            else if (scope == DecodeScope.AroundFocus)
            {
                int focusIndex = 0;
                bool found = false;
                for (int i = 0; i < n; i++)
                {
                    if (windows[i].Owns(focusSample)) { focusIndex = i; found = true; break; }
                }
                if (!found)
                {
                    focusIndex = focusSample >= windows[n - 1].OwnedEnd ? n - 1 : 0;
                }
                first = focusIndex - (take - 1) / 2;
                if (first < 0) first = 0;
                if (first > n - take) first = n - take;
            }
            else
            {
                first = 0;
            }
            return first;
        }

        /// <summary>The whole planner, with the defaults the window uses.</summary>
        public static DeepDecodePlan Build(long totalSamples, DecodeScope scope)
        {
            return Build(totalSamples, DefaultWindowSamples, DefaultGuardSamples,
                null, scope, DefaultMaxWindows, 0, 0);
        }

        /// <summary>R666 (A-PC-03): THE RESUMABLE SWEEP — the planner half
        /// of "incremental, and the whole stream, not one bounded window".
        ///
        /// <para>Identical window arithmetic to Build: the same stride, the
        /// same seam splits, the same guard clamp. The ONLY difference is
        /// WHICH windows a pass takes. Build takes a fixed slice decided by
        /// the scope, and takes that same slice every time it is called.
        /// BuildSweep takes the first maxWindows windows whose owned span
        /// has not been decoded yet — "not yet" being everything at or past
        /// resumeFromSample — and reports in ResumeFromSample where the
        /// next pass must pick up. A caller that keeps feeding the cursor
        /// back decodes the ENTIRE record across passes, in bounded,
        /// interruptible pieces, and knows at every moment how much is
        /// still undecoded.</para>
        ///
        /// <para>At the end of the record the cursor wraps to 0 and
        /// SweepWrapped says so: a live record keeps growing, so the sweep
        /// restarts rather than declaring itself finished with samples that
        /// did not exist when it started.</para></summary>
        public static DeepDecodePlan BuildSweep(long totalSamples, long maxWindowSamples,
            long guardSamples, long[] seams, int maxWindows,
            long resumeFromSample, long absoluteBaseSample)
        {
            var plan = new DeepDecodePlan();
            long budget = maxWindowSamples < 1 ? 1 : maxWindowSamples;
            plan.MaxWindowSamples = budget;
            plan.Guard = ClampGuard(budget, guardSamples);
            plan.AbsoluteBaseSample = absoluteBaseSample;
            plan.TotalSamples = totalSamples > 0 ? totalSamples : 0;

            long stride;
            List<DecodeWindow> all = PlanAll(totalSamples, budget, guardSamples, seams, out stride);
            plan.Stride = stride;
            plan.TotalWindows = all.Count;
            if (all.Count == 0)
            {
                plan.Complete = true;
                plan.SweepWrapped = true;
                plan.ResumeFromSample = 0;
                return plan;
            }
            int take = maxWindows < 1 ? 1 : maxWindows;
            if (take > all.Count) take = all.Count;
            long cursor = resumeFromSample > 0 ? resumeFromSample : 0;
            int first = 0;
            if (cursor > 0)
            {
                // The first window still owing work. A cursor past the end
                // restarts the sweep instead of planning nothing at all.
                first = all.Count;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].OwnedEnd > cursor) { first = i; break; }
                }
                if (first >= all.Count)
                {
                    first = 0;
                    plan.SweepWrapped = true;
                }
            }
            if (first + take > all.Count) take = all.Count - first;
            for (int i = 0; i < take; i++)
            {
                DecodeWindow w = all[first + i];
                plan.Add(new DecodeWindow(w.Start, w.End, w.OwnedStart, w.OwnedEnd, i));
            }
            // A pass reaching the final window is not a full-record pass
            // when it resumed in the middle of a segmented sweep.
            plan.Complete = first == 0 && take == all.Count;
            plan.CoveredStartSample = all[first].OwnedStart;
            plan.CoveredEndSample = all[first + take - 1].OwnedEnd;
            if (first + take >= all.Count)
            {
                // The sweep reached the end of the record: wrap.
                plan.ResumeFromSample = 0;
                plan.SweepWrapped = true;
            }
            else
            {
                plan.ResumeFromSample = plan.CoveredEndSample;
            }
            return plan;
        }

        /// <summary>The whole planner.</summary>
        public static DeepDecodePlan Build(long totalSamples, long maxWindowSamples,
            long guardSamples, long[] seams, DecodeScope scope, int maxWindows,
            long focusSample, long absoluteBaseSample)
        {
            var plan = new DeepDecodePlan();
            long budget = maxWindowSamples < 1 ? 1 : maxWindowSamples;
            plan.MaxWindowSamples = budget;
            plan.Guard = ClampGuard(budget, guardSamples);
            plan.AbsoluteBaseSample = absoluteBaseSample;
            plan.TotalSamples = totalSamples > 0 ? totalSamples : 0;

            long stride;
            List<DecodeWindow> all = PlanAll(totalSamples, budget, guardSamples, seams, out stride);
            plan.Stride = stride;
            plan.TotalWindows = all.Count;
            if (all.Count == 0)
            {
                plan.Complete = true;   // an empty record is trivially complete
                return plan;
            }
            int take;
            int first = SelectFirst(all, scope, maxWindows, focusSample, out take);
            for (int i = 0; i < take; i++)
            {
                DecodeWindow w = all[first + i];
                plan.Add(new DecodeWindow(w.Start, w.End, w.OwnedStart, w.OwnedEnd, i));
            }
            plan.Complete = take == all.Count;
            plan.CoveredStartSample = all[first].OwnedStart;
            plan.CoveredEndSample = all[first + take - 1].OwnedEnd;
            return plan;
        }
    }
}
