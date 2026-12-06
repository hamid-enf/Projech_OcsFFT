// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / DeepDecodeTests.cs
// ---------------------------------------------------------------------------
// R603 — the self-test of the deep-record decode planner.
//
// Every number here was produced by the INDEPENDENT python model in
// tools/mirrors/mirror_r603_deep_decode.py BEFORE this file existed, and
// two of them refuted the author's arithmetic on the way (the 10 MSa
// sample-work golden was guessed 11,424,768 and is really 11,425,408).
//
// The heart of the file is L6: decode each window in isolation, keep a row
// only when the window OWNS the sample the row starts on, and the union must
// equal the single-pass truth — that is the proof that windowing a deep
// record loses nothing and duplicates nothing.
//
// House rule: not one Check inside a loop. Loops compute booleans and
// counters; every law is asserted exactly once, so the assertion count of
// this file is countable by eye (R601's lesson).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DeepDecodeTests
    {
        // ------------------------------------------------------------------
        // the brute single-pass reference: frames of fixed length laid end to
        // end, restarting at every seam (a real decoder re-synchronises after
        // a burst gap). This is deliberately NOT the planner's code.
        // ------------------------------------------------------------------
        private static List<long> BruteRows(long total, long[] seams, long frameLen, long firstStart)
        {
            long[] walls = DeepDecodePlanner.NormaliseSeams(total, seams);
            var bounds = new List<long>(walls.Length + 2);
            bounds.Add(0);
            for (int i = 0; i < walls.Length; i++) bounds.Add(walls[i]);
            bounds.Add(total);
            var rows = new List<long>();
            for (int b = 0; b + 1 < bounds.Count; b++)
            {
                long a = bounds[b];
                long e = bounds[b + 1];
                long s = a + (b == 0 ? firstStart : 0);
                while (s + frameLen <= e)
                {
                    rows.Add(s);
                    s += frameLen;
                }
            }
            return rows;
        }

        /// <summary>What the planner actually keeps: every window decodes in
        /// isolation (it can only see rows wholly inside [Start,End)), and a
        /// row survives only when that window owns its start sample.</summary>
        private static List<long> PlannedRows(DeepDecodePlan plan, List<long> truth, long frameLen)
        {
            var kept = new List<long>();
            for (int wi = 0; wi < plan.Count; wi++)
            {
                DecodeWindow w = plan.Windows[wi];
                for (int i = 0; i < truth.Count; i++)
                {
                    long s = truth[i];
                    if (s < w.Start || s + frameLen > w.End) continue;
                    if (w.Owns(s)) kept.Add(s);
                }
            }
            return kept;
        }

        private static string JoinAll(List<DecodeWindow> windows)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < windows.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(windows[i].Describe());
            }
            return sb.ToString();
        }

        public static void Run()
        {
            long stride;

            // ==============================================================
            // G — the goldens, written out in full
            // ==============================================================
            List<DecodeWindow> g1 = DeepDecodePlanner.PlanAll(20, 8, 2, null, out stride);
            SelfTestHost.Check(stride == 4, "R603 G1: stride is budget minus both guards (8-2*2)",
                stride.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(
                JoinAll(g1) == "W(0,6|0,4) W(2,10|4,8) W(6,14|8,12) W(10,18|12,16) W(14,20|16,20)",
                "R603 G1: the 20-sample / 8-budget / 2-guard plan is exact", JoinAll(g1));

            long strideSeam;
            List<DecodeWindow> g2 = DeepDecodePlanner.PlanAll(20, 8, 2, new long[] { 9 }, out strideSeam);
            SelfTestHost.Check(
                JoinAll(g2) == "W(0,6|0,4) W(2,9|4,8) W(6,9|8,9) W(9,15|9,13) W(11,19|13,17) W(15,20|17,20)",
                "R603 G2: a seam at 9 splits the plan and shortens two windows", JoinAll(g2));
            bool g2NoCross = true;
            for (int i = 0; i < g2.Count; i++)
            {
                if (g2[i].Start < 9 && 9 < g2[i].End) g2NoCross = false;
            }
            SelfTestHost.Check(g2NoCross,
                "R603 G2: not one window spans the burst seam", JoinAll(g2));

            long strideG3;
            List<DecodeWindow> g3 = DeepDecodePlanner.PlanAll(20, 8, 0, null, out strideG3);
            SelfTestHost.Check(strideG3 == 8 && JoinAll(g3) == "W(0,8|0,8) W(8,16|8,16) W(16,20|16,20)",
                "R603 G3: guard 0 gives stride = budget and zero overlap", JoinAll(g3));

            // The former audit claimed this guard shape produced zero stride,
            // one-sample windows and dropped ownership. ClampGuard actually
            // leaves a two-sample stride; this exact seam fixture pins its
            // large (but non-zero and gap-free) plan rather than a model.
            long edgeGuardStride;
            List<DecodeWindow> edgeGuard = DeepDecodePlanner.PlanAll(200000,
                131072, 65536, new long[] { 65000, 65100 }, out edgeGuardStride);
            int[] edgeGuardSegments = new int[3];
            bool edgeGuardTiles = edgeGuardStride == 2 && edgeGuard.Count == 100000;
            for (int i = 0; i < edgeGuard.Count; i++)
            {
                DecodeWindow w = edgeGuard[i];
                if (w.OwnedStart < 65000) edgeGuardSegments[0]++;
                else if (w.OwnedStart < 65100) edgeGuardSegments[1]++;
                else edgeGuardSegments[2]++;
                if (w.OwnedLength != 2 || !w.Owns(w.OwnedStart)
                    || w.Owns(w.OwnedEnd)) edgeGuardTiles = false;
                if (i > 0 && edgeGuard[i - 1].OwnedEnd != w.OwnedStart)
                    edgeGuardTiles = false;
            }
            SelfTestHost.Check(edgeGuardTiles
                && edgeGuardSegments[0] == 32500
                && edgeGuardSegments[1] == 50
                && edgeGuardSegments[2] == 67450,
                "R603 audit regression: guard 65,536 clamps to 65,535 (stride 2), producing 32,500 / 50 / 67,450 positive-width windows that tile all three seam-separated segments",
                edgeGuardStride.ToString(CultureInfo.InvariantCulture) + " stride, "
                    + edgeGuard.Count.ToString(CultureInfo.InvariantCulture) + " windows; segments "
                    + edgeGuardSegments[0].ToString(CultureInfo.InvariantCulture) + "/"
                    + edgeGuardSegments[1].ToString(CultureInfo.InvariantCulture) + "/"
                    + edgeGuardSegments[2].ToString(CultureInfo.InvariantCulture));

            DeepDecodePlan g4 = DeepDecodePlanner.Build(10000000, 1 << 16, 4096, null,
                DecodeScope.WholeRecord, DeepDecodePlanner.DefaultMaxWindows, 0, 0);
            SelfTestHost.Check(g4.Stride == 57344 && g4.TotalWindows == 175,
                "R603 G4: a 10 MSa record is 175 windows of 57,344 owned samples",
                g4.TotalWindows.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(g4.SampleWork == 11425408,
                "R603 G4: the planner reads 11,425,408 samples for a 10 MSa record",
                g4.SampleWork.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(g4.Complete && g4.CoveredStartSample == 0 && g4.CoveredEndSample == 10000000,
                "R603 G4: and it is a COMPLETE plan over the whole record", g4.Describe());
            SelfTestHost.Check(g4.SampleWork * 100 / 10000000 == 114,
                "R603 G4: the guard costs 14 percent of one pass, not a multiple",
                (g4.SampleWork * 100 / 10000000).ToString(CultureInfo.InvariantCulture));

            // what the SHIPPED code did, said in the planner's own terms
            DeepDecodePlan g5 = DeepDecodePlanner.Build(10000000, 250000, 0, null,
                DecodeScope.NewestWindows, 1, 0, 0);
            SelfTestHost.Check(g5.Count == 1 && g5.CoveredStartSample == 9750000
                && g5.CoveredEndSample == 10000000 && !g5.Complete
                && Math.Abs(g5.CoveredFraction - 0.025) < 1e-12,
                "R603 G5: the old 250k live cap decoded 2.5% of a 10 MSa record, and the plan says so",
                g5.Describe());

            // ==============================================================
            // L1 — the owned ranges tile [0,total) exactly
            // ==============================================================
            long[] t1Totals = { 1, 7, 8, 9, 1000, 1000, 1000, 250001, 2097152 };
            long[] t1Budget = { 8, 8, 8, 8, 64, 64, 64, 4096, 65536 };
            long[] t1Guard = { 2, 2, 2, 2, 7, 7, 7, 128, 1024 };
            long[][] t1Seams = { null, null, null, null, null, new long[] { 313 },
                new long[] { 1, 999 }, null, new long[] { 1000, 500000, 2000000 } };
            bool tileOk = true;
            int multiWindowCases = 0;
            for (int c = 0; c < t1Totals.Length; c++)
            {
                long sTmp;
                List<DecodeWindow> ws = DeepDecodePlanner.PlanAll(t1Totals[c], t1Budget[c],
                    t1Guard[c], t1Seams[c], out sTmp);
                if (ws.Count < 1) { tileOk = false; continue; }
                if (ws.Count > 1) multiWindowCases++;
                if (ws[0].OwnedStart != 0) tileOk = false;
                if (ws[ws.Count - 1].OwnedEnd != t1Totals[c]) tileOk = false;
                for (int i = 0; i < ws.Count; i++)
                {
                    if (ws[i].OwnedStart >= ws[i].OwnedEnd) tileOk = false;
                    if (i + 1 < ws.Count && ws[i].OwnedEnd != ws[i + 1].OwnedStart) tileOk = false;
                }
            }
            SelfTestHost.Check(tileOk,
                "R603 L1: owned ranges tile the record exactly - no hole, no overlap, 0 to total");
            SelfTestHost.Check(multiWindowCases >= 7,
                "R603 L1 anti-vacuity: most fixtures really needed several windows",
                multiWindowCases.ToString(CultureInfo.InvariantCulture));

            // ==============================================================
            // L2 — Start <= OwnedStart < OwnedEnd <= End, always
            // ==============================================================
            long[] t2Guard = { 7, 0, 31, 10 };
            long[] t2Total = { 1000, 1000, 1000, 999 };
            long[] t2Budget = { 64, 64, 64, 100 };
            long[][] t2Seams = { null, null, null, new long[] { 250, 500, 750 } };
            bool containOk = true;
            int leadInSeen = 0, leadOutSeen = 0;
            for (int c = 0; c < t2Total.Length; c++)
            {
                long sTmp;
                List<DecodeWindow> ws = DeepDecodePlanner.PlanAll(t2Total[c], t2Budget[c],
                    t2Guard[c], t2Seams[c], out sTmp);
                for (int i = 0; i < ws.Count; i++)
                {
                    DecodeWindow w = ws[i];
                    if (!(w.Start <= w.OwnedStart && w.OwnedStart < w.OwnedEnd && w.OwnedEnd <= w.End))
                        containOk = false;
                    if (w.LeadIn > 0) leadInSeen++;
                    if (w.LeadOut > 0) leadOutSeen++;
                }
            }
            SelfTestHost.Check(containOk,
                "R603 L2: every owned range sits inside its own decode window");
            SelfTestHost.Check(leadInSeen > 0 && leadOutSeen > 0,
                "R603 L2 anti-vacuity: real lead-in and lead-out were produced",
                leadInSeen.ToString(CultureInfo.InvariantCulture) + " / "
                + leadOutSeen.ToString(CultureInfo.InvariantCulture));

            // ==============================================================
            // L3 — the per-window budget is never exceeded
            // ==============================================================
            long[] t3Total = { 1000, 1000, 5, 1048576, 16384 };
            long[] t3Budget = { 64, 64, 64, 16384, 3 };
            long[] t3Guard = { 7, 0, 7, 512, 5 };
            bool budgetOk = true;
            int capTouched = 0;
            for (int c = 0; c < t3Total.Length; c++)
            {
                long sTmp;
                List<DecodeWindow> ws = DeepDecodePlanner.PlanAll(t3Total[c], t3Budget[c],
                    t3Guard[c], null, out sTmp);
                for (int i = 0; i < ws.Count; i++)
                {
                    if (ws[i].Length > t3Budget[c]) budgetOk = false;
                    if (ws[i].Length == t3Budget[c]) capTouched++;
                }
            }
            SelfTestHost.Check(budgetOk && capTouched > 0,
                "R603 L3: no window is longer than the sample budget, and the budget is really reached",
                capTouched.ToString(CultureInfo.InvariantCulture) + " windows sit exactly on the cap");

            // ==============================================================
            // L4 — the guard is taken in full when the segment allows, never
            //      invented past a segment edge
            // ==============================================================
            bool guardExact = true;
            int fullGuards = 0, clippedGuards = 0;
            long[][] t4Seams = { null, new long[] { 200, 640 } };
            for (int c = 0; c < t4Seams.Length; c++)
            {
                long sTmp;
                List<DecodeWindow> ws = DeepDecodePlanner.PlanAll(1000, 64, 7, t4Seams[c], out sTmp);
                long[] walls = DeepDecodePlanner.NormaliseSeams(1000, t4Seams[c]);
                var bounds = new List<long>();
                bounds.Add(0);
                for (int i = 0; i < walls.Length; i++) bounds.Add(walls[i]);
                bounds.Add(1000);
                long want = DeepDecodePlanner.ClampGuard(64, 7);
                for (int i = 0; i < ws.Count; i++)
                {
                    DecodeWindow w = ws[i];
                    long segStart = 0, segEnd = 1000;
                    for (int b = 0; b < bounds.Count; b++)
                    {
                        if (bounds[b] <= w.OwnedStart && bounds[b] > segStart) segStart = bounds[b];
                    }
                    for (int b = bounds.Count - 1; b >= 0; b--)
                    {
                        if (bounds[b] > w.OwnedStart && bounds[b] < segEnd) segEnd = bounds[b];
                    }
                    long wantIn = Math.Min(want, w.OwnedStart - segStart);
                    long wantOut = Math.Min(want, segEnd - w.OwnedEnd);
                    if (w.LeadIn != wantIn || w.LeadOut != wantOut) guardExact = false;
                    if (w.LeadIn == want && want > 0) fullGuards++;
                    if (w.LeadIn < want) clippedGuards++;
                }
            }
            SelfTestHost.Check(guardExact,
                "R603 L4: lead-in and lead-out are exactly min(guard, room in the segment)");
            SelfTestHost.Check(fullGuards > 0 && clippedGuards > 0,
                "R603 L4 anti-vacuity: both full guards and segment-clipped guards occurred",
                fullGuards.ToString(CultureInfo.InvariantCulture) + " full / "
                + clippedGuards.ToString(CultureInfo.InvariantCulture) + " clipped");

            // ==============================================================
            // L5 — a burst seam is a hard wall
            // ==============================================================
            long[] t5Total = { 1000, 1000, 1000, 1048576 };
            long[] t5Budget = { 64, 64, 1000, 32768 };
            long[] t5Guard = { 7, 7, 100, 777 };
            long[][] t5Seams = { new long[] { 313 }, new long[] { 1, 2, 999 },
                new long[] { 500 }, new long[] { 5, 40000, 40001, 900000 } };
            int crossings = 0, wallsHit = 0;
            for (int c = 0; c < t5Total.Length; c++)
            {
                long sTmp;
                List<DecodeWindow> ws = DeepDecodePlanner.PlanAll(t5Total[c], t5Budget[c],
                    t5Guard[c], t5Seams[c], out sTmp);
                long[] walls = DeepDecodePlanner.NormaliseSeams(t5Total[c], t5Seams[c]);
                for (int k = 0; k < walls.Length; k++)
                {
                    bool onWall = false;
                    for (int i = 0; i < ws.Count; i++)
                    {
                        if (ws[i].Start < walls[k] && walls[k] < ws[i].End) crossings++;
                        if (ws[i].OwnedStart == walls[k]) onWall = true;
                    }
                    if (onWall) wallsHit++;
                }
            }
            SelfTestHost.Check(crossings == 0,
                "R603 L5: no window splices two hardware bursts across a seam",
                crossings.ToString(CultureInfo.InvariantCulture) + " crossings");
            SelfTestHost.Check(wallsHit >= 6,
                "R603 L5 anti-vacuity: the seams really did force window boundaries",
                wallsHit.ToString(CultureInfo.InvariantCulture));

            // ==============================================================
            // L6 — THE POINT OF THE GUARD: windowed union == single-pass truth
            // ==============================================================
            long[] t6Total = { 1000, 1000, 1000, 1000, 4096, 4096 };
            long[] t6Budget = { 64, 64, 64, 64, 256, 256 };
            long[] t6Guard = { 8, 8, 8, 8, 16, 16 };
            long[][] t6Seams = { null, null, null, new long[] { 333 },
                new long[] { 1000, 3000 }, null };
            long[] t6Frame = { 9, 9, 5, 7, 17, 1 };
            long[] t6First = { 0, 3, 1, 2, 5, 0 };
            bool unionExact = true, noDuplicates = true;
            int straddles = 0, totalTruthRows = 0;
            for (int c = 0; c < t6Total.Length; c++)
            {
                DeepDecodePlan plan = DeepDecodePlanner.Build(t6Total[c], t6Budget[c], t6Guard[c],
                    t6Seams[c], DecodeScope.WholeRecord, int.MaxValue, 0, 0);
                List<long> truth = BruteRows(t6Total[c], t6Seams[c], t6Frame[c], t6First[c]);
                List<long> kept = PlannedRows(plan, truth, t6Frame[c]);
                totalTruthRows += truth.Count;
                truth.Sort();
                kept.Sort();
                if (kept.Count != truth.Count) unionExact = false;
                else
                {
                    for (int i = 0; i < kept.Count; i++)
                    {
                        if (kept[i] != truth[i]) unionExact = false;
                    }
                }
                for (int i = 1; i < kept.Count; i++)
                {
                    if (kept[i] == kept[i - 1]) noDuplicates = false;
                }
                for (int wi = 0; wi + 1 < plan.Count; wi++)
                {
                    long edge = plan.Windows[wi].OwnedEnd;
                    for (int i = 0; i < truth.Count; i++)
                    {
                        if (truth[i] < edge && edge < truth[i] + t6Frame[c]) straddles++;
                    }
                }
            }
            SelfTestHost.Check(unionExact,
                "R603 L6: the union of the windowed decodes equals the single-pass truth, exactly");
            SelfTestHost.Check(noDuplicates,
                "R603 L6: and not one row is reported twice by two windows");
            SelfTestHost.Check(straddles > 0 && totalTruthRows > 1000,
                "R603 L6 anti-vacuity: frames really did straddle owned boundaries in those fixtures",
                straddles.ToString(CultureInfo.InvariantCulture) + " straddles over "
                + totalTruthRows.ToString(CultureInfo.InvariantCulture) + " rows");

            // ==============================================================
            // L7 — a record that already fits is ONE pass with no overhead
            // ==============================================================
            bool singleOk = true;
            long[] t7Total = { 1, 100, 4096 - 256 };
            for (int c = 0; c < t7Total.Length; c++)
            {
                long sTmp;
                List<DecodeWindow> ws = DeepDecodePlanner.PlanAll(t7Total[c], 4096, 128, null, out sTmp);
                if (ws.Count != 1) singleOk = false;
                else if (ws[0].Start != 0 || ws[0].End != t7Total[c]
                    || ws[0].LeadIn != 0 || ws[0].LeadOut != 0) singleOk = false;
            }
            long strideSplit;
            List<DecodeWindow> split = DeepDecodePlanner.PlanAll(4096 - 256 + 1, 4096, 128, null, out strideSplit);
            SelfTestHost.Check(singleOk,
                "R603 L7: a record inside the stride is one window with no guard overhead at all");
            SelfTestHost.Check(split.Count == 2,
                "R603 L7 anti-vacuity: one sample past the stride really does split in two",
                split.Count.ToString(CultureInfo.InvariantCulture));

            // ==============================================================
            // L8 — the duplicated work is linear, never quadratic
            // ==============================================================
            bool overheadOk = true, linearOk = true;
            int overheadSeen = 0;
            long[] t8Total = { 1048576, 4194304, 100000 };
            long[] t8Budget = { 16384, 65536, 4096 };
            long[] t8Guard = { 512, 1024, 128 };
            for (int c = 0; c < t8Total.Length; c++)
            {
                DeepDecodePlan plan = DeepDecodePlanner.Build(t8Total[c], t8Budget[c], t8Guard[c],
                    null, DecodeScope.WholeRecord, int.MaxValue, 0, 0);
                long overhead = plan.SampleWork - t8Total[c];
                long bound = 2 * DeepDecodePlanner.ClampGuard(t8Budget[c], t8Guard[c]) * (plan.Count - 1);
                if (overhead > bound) overheadOk = false;
                if (plan.SampleWork >= 3 * t8Total[c]) linearOk = false;
                if (overhead > 0) overheadSeen++;
            }
            SelfTestHost.Check(overheadOk && linearOk,
                "R603 L8: guard duplication stays under 2*guard per boundary and the work stays O(n)");
            SelfTestHost.Check(overheadSeen == 3,
                "R603 L8 anti-vacuity: all three deep fixtures really paid guard overhead",
                overheadSeen.ToString(CultureInfo.InvariantCulture));

            // ==============================================================
            // L9 — the three scopes pick the run they promise
            // ==============================================================
            long strideScope;
            List<DecodeWindow> allScope = DeepDecodePlanner.PlanAll(10000, 1000, 50, null, out strideScope);
            int nScope = allScope.Count;
            DeepDecodePlan whole3 = DeepDecodePlanner.Build(10000, 1000, 50, null,
                DecodeScope.WholeRecord, 3, 0, 0);
            DeepDecodePlan newest3 = DeepDecodePlanner.Build(10000, 1000, 50, null,
                DecodeScope.NewestWindows, 3, 0, 0);
            DeepDecodePlan full = DeepDecodePlanner.Build(10000, 1000, 50, null,
                DecodeScope.WholeRecord, int.MaxValue, 0, 0);
            SelfTestHost.Check(nScope >= 11 && whole3.Count == 3 && whole3.CoveredStartSample == 0
                && !whole3.Complete,
                "R603 L9: WHOLE with a budget takes the OLDEST run and admits it is not complete",
                whole3.Describe());
            SelfTestHost.Check(newest3.Count == 3 && newest3.CoveredEndSample == 10000
                && newest3.CoveredStartSample == allScope[nScope - 3].OwnedStart,
                "R603 L9: NEWEST takes the newest run and its start is exact",
                newest3.Describe());
            SelfTestHost.Check(full.Complete && full.CoveredStartSample == 0
                && full.CoveredEndSample == 10000 && full.Count == nScope,
                "R603 L9: an unbudgeted plan is complete and covers everything", full.Describe());
            long focus = allScope[nScope / 2].OwnedStart + 1;
            DeepDecodePlan around = DeepDecodePlanner.Build(10000, 1000, 50, null,
                DecodeScope.AroundFocus, 3, focus, 0);
            DeepDecodePlan edgeL = DeepDecodePlanner.Build(10000, 1000, 50, null,
                DecodeScope.AroundFocus, 3, 0, 0);
            DeepDecodePlan edgeR = DeepDecodePlanner.Build(10000, 1000, 50, null,
                DecodeScope.AroundFocus, 3, 9999, 0);
            SelfTestHost.Check(around.Count == 3 && around.CoveredStartSample <= focus
                && focus < around.CoveredEndSample,
                "R603 L9: AROUND really contains the focus sample", around.Describe());
            SelfTestHost.Check(edgeL.CoveredStartSample == 0 && edgeR.CoveredEndSample == 10000,
                "R603 L9: AROUND clamps cleanly at both ends of the record");

            // ==============================================================
            // L10 — whatever the budget keeps is a CONTIGUOUS interval
            // ==============================================================
            bool runContiguous = true, budgetExact = true, coveredExact = true;
            DecodeScope[] scopes = { DecodeScope.WholeRecord, DecodeScope.NewestWindows,
                DecodeScope.AroundFocus };
            int[] budgets = { 1, 2, 5, int.MaxValue };
            for (int s = 0; s < scopes.Length; s++)
            {
                for (int b = 0; b < budgets.Length; b++)
                {
                    DeepDecodePlan plan = DeepDecodePlanner.Build(10000, 1000, 50, null,
                        scopes[s], budgets[b], 4321, 0);
                    for (int i = 0; i + 1 < plan.Count; i++)
                    {
                        if (plan.Windows[i].OwnedEnd != plan.Windows[i + 1].OwnedStart)
                            runContiguous = false;
                    }
                    int want = budgets[b] < plan.TotalWindows ? budgets[b] : plan.TotalWindows;
                    if (plan.Count != want) budgetExact = false;
                    if (plan.CoveredStartSample != plan.Windows[0].OwnedStart
                        || plan.CoveredEndSample != plan.Windows[plan.Count - 1].OwnedEnd)
                        coveredExact = false;
                }
            }
            SelfTestHost.Check(runContiguous,
                "R603 L10: a budgeted plan is a contiguous run, never a lace of islands");
            SelfTestHost.Check(budgetExact && coveredExact,
                "R603 L10: the budget is honoured exactly and the covered range matches the run");

            // ==============================================================
            // L11 — a guard wider than the budget allows is clamped, visibly
            // ==============================================================
            SelfTestHost.Check(DeepDecodePlanner.ClampGuard(4096, 128) == 128
                && DeepDecodePlanner.ClampGuard(100, 500) == 49
                && DeepDecodePlanner.ClampGuard(1, 7) == 0
                && DeepDecodePlanner.ClampGuard(2, 7) == 0
                && DeepDecodePlanner.ClampGuard(3, 7) == 1,
                "R603 L11: the guard clamp table is exact");
            DeepDecodePlan clamped = DeepDecodePlanner.Build(1000, 100, 500, null,
                DecodeScope.WholeRecord, int.MaxValue, 0, 0);
            bool clampedInside = true;
            for (int i = 0; i < clamped.Count; i++)
            {
                if (clamped.Windows[i].Length > 100) clampedInside = false;
            }
            SelfTestHost.Check(clamped.Guard == 49 && clamped.Stride == 2 && clampedInside,
                "R603 L11: the plan reports the clamped guard and still fits the budget",
                clamped.Guard.ToString(CultureInfo.InvariantCulture) + " / "
                + clamped.Stride.ToString(CultureInfo.InvariantCulture));

            // ==============================================================
            // L12 — the absolute time base (the wrapped-ring bug)
            // ==============================================================
            const long wrappedBase = 26214400;      // a 100 MB ring that wrapped once
            DeepDecodePlan abs = DeepDecodePlanner.Build(250000, 65536, 2048, null,
                DecodeScope.WholeRecord, int.MaxValue, 0, wrappedBase);
            bool absOk = true;
            long prevAbs = -1;
            for (int i = 0; i < abs.Count; i++)
            {
                long a = abs.AbsoluteStart(abs.Windows[i]);
                if (a != wrappedBase + abs.Windows[i].Start) absOk = false;
                if (a <= prevAbs) absOk = false;
                prevAbs = a;
            }
            SelfTestHost.Check(abs.Count >= 4 && absOk
                && abs.AbsoluteStart(abs.Windows[0]) == wrappedBase,
                "R603 L12: absolute window starts are base+start and strictly increase",
                abs.Count.ToString(CultureInfo.InvariantCulture) + " windows");
            double honest = (wrappedBase + 250000) / 1.0e6;
            double naive = 250000 / 1.0e6;
            SelfTestHost.Check(Math.Abs(honest - 26.4644) < 1e-4 && Math.Abs(naive - 0.25) < 1e-12
                && honest > 100 * naive,
                "R603 L12: the Count-only time base was 100x wrong after one ring wrap",
                naive.ToString("0.####", CultureInfo.InvariantCulture) + " s vs "
                + honest.ToString("0.####", CultureInfo.InvariantCulture) + " s");
            SelfTestHost.Check(Math.Abs(abs.WindowOffsetSeconds(abs.Windows[0], 1.0e6) - 26.2144) < 1e-9
                && abs.WindowOffsetSeconds(abs.Windows[0], 0.0) == 0.0,
                "R603 L12: the per-window decode offset is the absolute start over the rate");

            // ==============================================================
            // L13 — pure function, and still honest past a 32-bit index
            // ==============================================================
            long sA, sB;
            List<DecodeWindow> detA = DeepDecodePlanner.PlanAll(1048576, 16384, 512,
                new long[] { 7, 100000 }, out sA);
            List<DecodeWindow> detB = DeepDecodePlanner.PlanAll(1048576, 16384, 512,
                new long[] { 7, 100000 }, out sB);
            SelfTestHost.Check(sA == sB && JoinAll(detA) == JoinAll(detB),
                "R603 L13: the planner is a pure function of its inputs");
            const long huge = 4294979641L;          // 2^32 + 12345
            DeepDecodePlan bigPlan = DeepDecodePlanner.Build(huge, 1 << 20, 4096, null,
                DecodeScope.NewestWindows, 4, 0, 0);
            bool bigInside = true;
            for (int i = 0; i < bigPlan.Count; i++)
            {
                if (bigPlan.Windows[i].Length > (1 << 20)) bigInside = false;
            }
            SelfTestHost.Check(bigPlan.TotalWindows > 4000 && bigPlan.CoveredEndSample == huge
                && !bigPlan.Complete && bigInside,
                "R603 L13: a record past 2^32 samples plans in longs and stays inside the budget",
                bigPlan.TotalWindows.ToString(CultureInfo.InvariantCulture) + " windows");

            // ==============================================================
            // L14 — the degenerate records
            // ==============================================================
            DeepDecodePlan empty = DeepDecodePlanner.Build(0, 4096, 128, null,
                DecodeScope.WholeRecord, int.MaxValue, 0, 0);
            DeepDecodePlan one = DeepDecodePlanner.Build(1, 4096, 128, null,
                DecodeScope.WholeRecord, int.MaxValue, 0, 0);
            DeepDecodePlan negative = DeepDecodePlanner.Build(-5, 4096, 128, null,
                DecodeScope.WholeRecord, int.MaxValue, 0, 0);
            SelfTestHost.Check(empty.Count == 0 && empty.TotalWindows == 0 && empty.Complete
                && one.Count == 1 && one.CoveredEndSample == 1
                && negative.Count == 0,
                "R603 L14: empty, single-sample and negative records are all handled without a crash");

            // ==============================================================
            // L15 — seam normalisation
            // ==============================================================
            long sRef;
            string reference = JoinAll(DeepDecodePlanner.PlanAll(1000, 64, 7,
                new long[] { 200, 600 }, out sRef));
            long[][] variants = {
                new long[] { 600, 200 },
                new long[] { 200, 200, 600 },
                new long[] { 0, 200, 600, 1000 },
                new long[] { -9, 200, 600, 5000 },
                new long[] { 200, 600, 600 } };
            bool normOk = true;
            for (int v = 0; v < variants.Length; v++)
            {
                long sTmp;
                if (JoinAll(DeepDecodePlanner.PlanAll(1000, 64, 7, variants[v], out sTmp)) != reference)
                    normOk = false;
            }
            long sDiff;
            string differs = JoinAll(DeepDecodePlanner.PlanAll(1000, 64, 7,
                new long[] { 201, 600 }, out sDiff));
            SelfTestHost.Check(normOk,
                "R603 L15: unsorted, duplicated and out-of-range seams all normalise to one plan");
            SelfTestHost.Check(differs != reference,
                "R603 L15 anti-vacuity: a genuinely different seam set gives a different plan");

            // ==============================================================
            // L16 — the surface the UI reads
            // ==============================================================
            SelfTestHost.Check(g5.Describe().IndexOf("INCOMPLETE", StringComparison.Ordinal) >= 0
                && g5.Describe().IndexOf("2.5%", StringComparison.Ordinal) >= 0
                && g4.Describe().IndexOf("INCOMPLETE", StringComparison.Ordinal) < 0,
                "R603 L16: the status line says INCOMPLETE and the real percentage when it is",
                g5.Describe());
            DecodeWindow owner = full.OwnerOf(5000);
            SelfTestHost.Check(owner != null && owner.Owns(5000) && full.OwnerOf(-1) == null
                && full.OwnerOf(10000) == null,
                "R603 L16: OwnerOf finds the owning window and refuses samples outside the record");
            long[] widened = DeepDecodePlanner.Widen(new int[] { 3, 9, 27 });
            SelfTestHost.Check(widened.Length == 3 && widened[0] == 3 && widened[2] == 27
                && DeepDecodePlanner.Widen(null).Length == 0,
                "R603 L16: int segment starts widen to longs without losing a value");

            // ==============================================================
            // L17 — LiveRecord now hands out the absolute base it always knew
            // ==============================================================
            var ring = new LiveRecord(256, 16);     // 64 samples of capacity
            var block = new uint[16];
            for (int i = 0; i < block.Length; i++) block[i] = (uint)i;
            long droppedTotal = 0;
            for (int i = 0; i < 10; i++)
            {
                droppedTotal += ring.Append(block, block.Length, i == 0);
            }
            SelfTestHost.Check(ring.CapacitySamples == 64 && ring.Count == 64
                && ring.DroppedSamples == 96 && droppedTotal == 96,
                "R603 L17: a 64-sample ring fed 160 samples holds 64 and reports 96 dropped",
                ring.Describe());
            SelfTestHost.Check(ring.OldestAbsoluteSample == 96
                && ring.NewestAbsoluteSampleExclusive == 160
                && ring.TotalAppendedSamples == 160,
                "R603 L17: the oldest held sample is absolute 96, not 0");
            SelfTestHost.Check(ring.TotalAppendedSamples
                == ring.DroppedSamples + ring.Count,
                "R603 L17: TotalAppended == Dropped + Count is an invariant of the ring");
            SelfTestHost.Check(Math.Abs(ring.NewestSampleSeconds(1000.0) - 0.160) < 1e-12
                && ring.NewestSampleSeconds(0.0) == 0.0
                && Math.Abs(ring.Count / 1000.0 - 0.064) < 1e-12,
                "R603 L17: the honest newest-sample time is 0.160 s where Count alone said 0.064 s");

            // ==============================================================
            // L18 — THE MERGE'S WEAK POINT: a decoder reports SECONDS, so the
            // merge has to turn a time back into a sample index to decide
            // ownership. The round-trip must be exact on the whole rate
            // ladder, and a constant sub-sample bias must still leave every
            // row with exactly ONE owner.
            // ==============================================================
            double[] ladder = { 1000.0, 3700.0, 12500.0, 100000.0, 250000.0, 1.0e6,
                2.0e6, 3.58e6, 5.0e6, 10.0e6, 48000.0, 44100.0 };
            long[] ladderIndices = { 0, 1, 2, 4095, 4096, 57343, 57344, 61439,
                65535, 65536, 100000, 1000000 };
            int roundTripMismatches = 0;
            int roundTripTested = 0;
            for (int r = 0; r < ladder.Length; r++)
            {
                for (int k = 0; k < ladderIndices.Length; k++)
                {
                    long idx = ladderIndices[k];
                    long back = (long)Math.Floor((idx / ladder[r]) * ladder[r] + 0.5);
                    roundTripTested++;
                    if (back != idx) roundTripMismatches++;
                }
            }
            SelfTestHost.Check(roundTripMismatches == 0 && roundTripTested == ladder.Length * ladderIndices.Length,
                "R603 L18: sample -> seconds -> sample is exact across the whole preset rate ladder",
                roundTripMismatches.ToString(CultureInfo.InvariantCulture) + " of "
                + roundTripTested.ToString(CultureInfo.InvariantCulture));

            const double biasRate = 1.0e6;
            double[] biases = { 0.0, 0.5, -0.25, 0.49, -0.5 };
            DeepDecodePlan biasPlan = DeepDecodePlanner.Build(4096, 256, 16, null,
                DecodeScope.WholeRecord, int.MaxValue, 0, 0);
            List<long> biasTruth = BruteRows(4096, null, 17, 5);
            bool biasExact = true;
            bool biasUnique = true;
            for (int b = 0; b < biases.Length; b++)
            {
                var kept = new List<long>();
                for (int wi = 0; wi < biasPlan.Count; wi++)
                {
                    DecodeWindow w = biasPlan.Windows[wi];
                    for (int i = 0; i < biasTruth.Count; i++)
                    {
                        long s = biasTruth[i];
                        if (s < w.Start || s + 17 > w.End) continue;
                        double localSeconds = (s - w.Start + biases[b]) / biasRate;
                        long recovered = w.Start + (long)Math.Floor(localSeconds * biasRate + 0.5);
                        if (w.Owns(recovered)) kept.Add(s);
                    }
                }
                kept.Sort();
                if (kept.Count != biasTruth.Count) biasExact = false;
                else
                {
                    for (int i = 0; i < kept.Count; i++)
                    {
                        if (kept[i] != biasTruth[i]) biasExact = false;
                    }
                }
                for (int i = 1; i < kept.Count; i++)
                {
                    if (kept[i] == kept[i - 1]) biasUnique = false;
                }
            }
            biasTruth.Sort();
            SelfTestHost.Check(biasExact && biasUnique && biasTruth.Count > 200,
                "R603 L18: a constant sub-sample bias still leaves every row with exactly one owning window",
                biasTruth.Count.ToString(CultureInfo.InvariantCulture) + " rows over 5 biases");

            DeepDecodePlan defTenPre = DeepDecodePlanner.Build(10000000,
                DeepDecodePlanner.DefaultWindowSamples,
                DeepDecodePlanner.DefaultGuardSamples, null,
                DecodeScope.WholeRecord, DeepDecodePlanner.DefaultMaxWindows, 0, 0);
            // ==============================================================
            // L19 — THE SAFETY ZONE. The shipped defaults must leave every
            // capture that already worked on exactly the old single-pass
            // path: the board's own deepest capture AND the 250,000-sample
            // live cap R603 removed both have to fit inside one window.
            // ==============================================================
            long defaultStride = DeepDecodePlanner.DefaultWindowSamples
                - 2L * DeepDecodePlanner.DefaultGuardSamples;
            long strideOne;
            List<DecodeWindow> atStride = DeepDecodePlanner.PlanAll(defaultStride,
                DeepDecodePlanner.DefaultWindowSamples,
                DeepDecodePlanner.DefaultGuardSamples, null, out strideOne);
            long strideTwo;
            List<DecodeWindow> pastStride = DeepDecodePlanner.PlanAll(defaultStride + 1,
                DeepDecodePlanner.DefaultWindowSamples,
                DeepDecodePlanner.DefaultGuardSamples, null, out strideTwo);
            long ownedSum = 0L;
            for (int i = 0; i < defTenPre.Count; i++) ownedSum += defTenPre.Windows[i].OwnedLength;
            SelfTestHost.Check(ownedSum == 10000000L,
                "R603 L19: the owned lengths of the default plan tile the record exactly",
                ownedSum.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(defaultStride == 917504
                && LogicLaws.MaxDepth <= defaultStride
                && 250000L <= defaultStride,
                "R603 L19: the default stride is 917,504 and contains both the board's MaxDepth and the old 250k live cap",
                defaultStride.ToString(CultureInfo.InvariantCulture));
            SelfTestHost.Check(atStride.Count == 1 && atStride[0].LeadIn == 0
                && atStride[0].LeadOut == 0 && pastStride.Count == 2,
                "R603 L19: a record on the stride is one unchanged pass; one sample past it splits",
                atStride.Count.ToString(CultureInfo.InvariantCulture) + " then "
                + pastStride.Count.ToString(CultureInfo.InvariantCulture));
            DeepDecodePlan defTen = DeepDecodePlanner.Build(10000000,
                DeepDecodePlanner.DefaultWindowSamples,
                DeepDecodePlanner.DefaultGuardSamples, null,
                DecodeScope.WholeRecord, DeepDecodePlanner.DefaultMaxWindows, 0, 0);
            SelfTestHost.Check(defTen.Count == 11 && defTen.SampleWork == 11310720
                && defTen.Complete,
                "R603 L19: the default plan reads a 10 MSa record in 11 windows for 13.1% extra",
                defTen.Count.ToString(CultureInfo.InvariantCulture) + " / "
                + defTen.SampleWork.ToString(CultureInfo.InvariantCulture));

            var fresh = new LiveRecord(4096, 64);
            fresh.Append(block, block.Length, true);
            SelfTestHost.Check(fresh.OldestAbsoluteSample == 0
                && fresh.NewestAbsoluteSampleExclusive == 16
                && !fresh.Overflowed,
                "R603 L17: before any wrap the absolute base is 0 and nothing changed");
        }
    }
}
