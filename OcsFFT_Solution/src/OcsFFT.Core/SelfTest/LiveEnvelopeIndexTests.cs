// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / LiveEnvelopeIndexTests.cs
// ---------------------------------------------------------------------------
// R283: pins the Live Envelope Index against the LEGACY fold. The legacy
// fold below is RenderStreamWindow's window selection + raw per-sample
// loop, ported verbatim (the epoch ranges under the gate, the epsilon law,
// the clamp, the window filter, the newest-first epoch walk and its break).
// Every fuzz case builds a random multi-epoch stream (holes, rate changes),
// ingests it through the index in random chunks, evicts like the ring does,
// picks a random window / bucket count, and requires the index path (block
// summaries + raw ranges) to equal the legacy fold in EVERY bucket:
// bHas identical, bMin/bMax value-equal (== ; the sign of a zero is the
// only bit the order statistics may differ in), `any` identical.
// =====================================================================
using System;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core
{
    internal static class LiveEnvelopeIndexTests
    {
        private sealed class Ep
        {
            public long Start;
            public double X0;
            public double Dx;
        }

        private sealed class RecordedByteSource
        {
            public Ep[] Epochs;
            public double[] All;         // All[g] = the sample of global index g
            public long Total;
        }

        // ---- the generator ------------------------------------------------

        private static double Sample(Random r, int kind, long g, double[] state)
        {
            switch (kind)
            {
                case 0: return r.NextDouble() * 2.0 - 1.0;                                   // noise
                case 1: return Math.Sin(g * 0.001) + (r.NextDouble() - 0.5) * 0.05;          // sine + noise
                case 2: return (g % 5000) * 1e-3;                                            // saw
                case 3: return ((g / 700) % 2 == 0) ? 3.3 : 0.0;                             // square
                case 4: return 1.25;                                                         // constant
                case 5:
                    state[0] += (r.NextDouble() - 0.5);                                      // random walk
                    return state[0];
                case 6: return (r.Next(2000) == 0) ? (r.Next(2) == 0 ? 1.0e6 : -1.0e6) : r.NextDouble() * 1e-3;   // rare spikes
                case 7: return r.NextDouble() * 1e-300;                                      // tiny
                default: return (r.NextDouble() - 0.5) * 1.0e12;                             // huge
            }
        }

        private static RecordedByteSource MakeStream(Random r, long targetTotal, int kind, bool allowRateChange)
        {
            int ec = 1 + r.Next(4);
            Ep[] eps = new Ep[ec];
            long start = 0;
            double x = r.NextDouble() * 5.0;
            double dx = (1 + r.Next(9)) * 1e-6;
            long[] lens = new long[ec];
            long remaining = targetTotal;
            for (int i = 0; i < ec; i++)
            {
                lens[i] = (i == ec - 1) ? remaining : Math.Max(1, remaining / (ec - i) + r.Next(1000));
                if (lens[i] > remaining) lens[i] = remaining;
                remaining -= lens[i];
            }
            double[] all = new double[targetTotal];
            double[] state = new double[1];
            long g = 0;
            for (int i = 0; i < ec; i++)
            {
                if (i > 0)
                {
                    x += eps[i - 1].Dx * (lens[i - 1] + r.Next(0, 50000));       // a hole of random length
                    if (allowRateChange && r.Next(2) == 0) dx = (1 + r.Next(9)) * 1e-6;
                }
                eps[i] = new Ep { Start = start, X0 = x, Dx = dx };
                for (long k = 0; k < lens[i]; k++, g++) all[g] = Sample(r, kind, g, state);
                start += lens[i];
                x += 0;   // x of epoch i+1 is derived from epoch i's end above
            }
            RecordedByteSource s = new RecordedByteSource();
            s.Epochs = eps;
            s.All = all;
            s.Total = targetTotal;
            return s;
        }

        private static LiveEnvelopeIndex Ingest(Random r, RecordedByteSource s, long ringCap, bool progressiveEvict)
        {
            LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
            lei.Reserve(ringCap);
            for (int e = 0; e < s.Epochs.Length; e++)
            {
                long eStart = s.Epochs[e].Start;
                long eEnd = (e + 1 < s.Epochs.Length ? s.Epochs[e + 1].Start : s.Total);   // exclusive
                lei.Seal();
                long g = eStart;
                while (g < eEnd)
                {
                    long chunk = 1 + r.Next(r.Next(4) == 0 ? 20000 : 600);
                    if (g + chunk > eEnd) chunk = eEnd - g;
                    lei.Append(s.All, (int)g, (int)chunk, g);
                    g += chunk;
                    if (progressiveEvict)
                    {
                        long ringStart = Math.Max(0, g - ringCap);
                        lei.EvictBefore(ringStart);
                    }
                }
            }
            return lei;
        }

        // ---- the legacy fold (verbatim port) ---------------------------------

        private sealed class FoldWindow
        {
            public double Left, Right, BucketSpan;
            public int Buckets;
            public long RingStart;
            public long[] ELo, EHi;
        }

        private static FoldWindow MakeWindow(Random r, RecordedByteSource s, long ringStart, int buckets, double widthSamples, double rightOffsetSamples)
        {
            Ep newest = s.Epochs[s.Epochs.Length - 1];
            double xNewest = newest.X0 + (s.Total - 1 - newest.Start) * newest.Dx;
            double right = xNewest - rightOffsetSamples * newest.Dx;
            double left = right - widthSamples * newest.Dx;
            return MakeWindowLR(s, ringStart, buckets, left, right);
        }

        private static FoldWindow MakeWindowLR(RecordedByteSource s, long ringStart, int buckets, double left, double right)
        {
            FoldWindow w = new FoldWindow();
            Ep newest = s.Epochs[s.Epochs.Length - 1];
            w.Right = right;
            w.Left = left;
            double windowSamples = (w.Right - w.Left) / newest.Dx + 1.0;
            w.Buckets = buckets;
            double strideR = windowSamples / buckets;
            w.BucketSpan = strideR * newest.Dx;
            w.RingStart = ringStart;
            int ec = s.Epochs.Length;
            w.ELo = new long[ec];
            w.EHi = new long[ec];
            for (int ei = 0; ei < ec; ei++)
            {
                w.ELo[ei] = 0;
                w.EHi[ei] = -1;
                Ep ep = s.Epochs[ei];
                if (ep.Dx <= 0) continue;
                long eLast = (ei + 1 < ec ? s.Epochs[ei + 1].Start : s.Total) - 1;
                if (eLast < ep.Start || eLast < ringStart) continue;
                long iHi = ep.Start + (long)Math.Floor((w.Right - ep.X0) / ep.Dx + 1e-9);
                if (iHi > eLast) iHi = eLast;
                long iLo = ep.Start + (long)Math.Ceiling((w.Left - ep.X0) / ep.Dx - 1e-9);
                long floorIdx = ep.Start < ringStart ? ringStart : ep.Start;
                if (iLo < floorIdx) iLo = floorIdx;
                if (iHi < iLo) continue;
                w.ELo[ei] = iLo;
                w.EHi[ei] = iHi;
            }
            return w;
        }

        private static bool LegacyFold(RecordedByteSource s, FoldWindow w, double[] bMin, double[] bMax, bool[] bHas)
        {
            bool any = false;
            for (int b = 0; b < w.Buckets; b++) bHas[b] = false;
            int ec = s.Epochs.Length;
            for (int ei = ec - 1; ei >= 0; ei--)
            {
                if (w.EHi[ei] < w.ELo[ei]) continue;
                Ep ep = s.Epochs[ei];
                long eLast = (ei + 1 < ec ? s.Epochs[ei + 1].Start : s.Total) - 1;
                for (long g = w.ELo[ei]; g <= w.EHi[ei]; g++)
                {
                    double xv = ep.X0 + (g - ep.Start) * ep.Dx;
                    if (xv < w.Left || xv > w.Right) continue;
                    double v = s.All[g];
                    int b = (int)((xv - w.Left) / w.BucketSpan + 1e-9);
                    if (b < 0) b = 0;
                    if (b >= w.Buckets) b = w.Buckets - 1;
                    if (!bHas[b]) { bHas[b] = true; bMin[b] = v; bMax[b] = v; }
                    else
                    {
                        if (v < bMin[b]) bMin[b] = v;
                        if (v > bMax[b]) bMax[b] = v;
                    }
                    any = true;
                }
                if (ep.X0 + (eLast - ep.Start) * ep.Dx <= w.Left) break;
            }
            return any;
        }

        /// <summary>The index path exactly as the chart will run it: the
        /// block fold per epoch (newest first, the legacy break), then the
        /// raw ranges folded with their own epoch's parameters. Returns
        /// false when the index refused (the caller would run legacy).</summary>
        private static bool LeiFold(LiveEnvelopeIndex lei, RecordedByteSource s, FoldWindow w,
            double[] bMin, double[] bMax, bool[] bHas, LeiRawRanges raw, out bool any, out int interiorBlocks)
        {
            any = false;
            interiorBlocks = 0;
            for (int b = 0; b < w.Buckets; b++) bHas[b] = false;
            raw.Clear();
            int ec = s.Epochs.Length;
            for (int ei = ec - 1; ei >= 0; ei--)
            {
                if (w.EHi[ei] < w.ELo[ei]) continue;
                Ep ep = s.Epochs[ei];
                long eLast = (ei + 1 < ec ? s.Epochs[ei + 1].Start : s.Total) - 1;
                raw.CurrentTag = ei;
                int ib;
                if (!lei.FoldEpoch(w.ELo[ei], w.EHi[ei], ep.Start, ep.X0, ep.Dx, w.Left, w.BucketSpan, w.Buckets,
                    bMin, bMax, bHas, raw, ref any, out ib))
                {
                    return false;
                }
                interiorBlocks += ib;
                if (ep.X0 + (eLast - ep.Start) * ep.Dx <= w.Left) break;
            }
            for (int k = 0; k < raw.N; k++)
            {
                Ep ep = s.Epochs[raw.Tag[k]];
                // (the chart copies each range from its ring under the gate; the test reads the reference array)
                LiveEnvelopeIndex.FoldRawRange(s.All, (int)raw.Start[k], raw.Start[k], raw.Count[k],
                    ep.Start, ep.X0, ep.Dx, w.Left, w.Right, w.BucketSpan, w.Buckets, bMin, bMax, bHas, ref any);
            }
            return true;
        }

        private static string Compare(FoldWindow w, bool anyA, double[] aMin, double[] aMax, bool[] aHas,
            bool anyB, double[] bMin, double[] bMax, bool[] bHas)
        {
            if (anyA != anyB) return "any " + anyA + " vs " + anyB;
            for (int b = 0; b < w.Buckets; b++)
            {
                if (aHas[b] != bHas[b]) return "bucket " + b + " has " + aHas[b] + " vs " + bHas[b];
                if (!aHas[b]) continue;
                if (!(aMin[b] == bMin[b])) return "bucket " + b + " min " + aMin[b].ToString("R") + " vs " + bMin[b].ToString("R");
                if (!(aMax[b] == bMax[b])) return "bucket " + b + " max " + aMax[b].ToString("R") + " vs " + bMax[b].ToString("R");
            }
            return null;
        }

        // ---- the cases ----------------------------------------------------------

        public static void Run()
        {
            SelfTestHost.Section("Live Envelope Index (render-cost law, bit-exact with the legacy fold)");

            // T1/T2/T4/T8: the differential fuzz (legacy == index path, every bucket)
            Random r = new Random(283001);
            int cases = 0, failures = 0, refused = 0, usedBlocks = 0;
            string firstFailure = null;
            double[] bMinL = new double[4096], bMaxL = new double[4096];
            bool[] bHasL = new bool[4096];
            double[] bMinI = new double[4096], bMaxI = new double[4096];
            bool[] bHasI = new bool[4096];
            LeiRawRanges raw = new LeiRawRanges();
            int N = FuzzCases;
            for (int iter = 0; iter < N; iter++)
            {
                int kind = r.Next(9);
                long total = 2000 + r.Next(r.Next(5) == 0 ? 250000 : 60000);
                RecordedByteSource s = MakeStream(r, total, kind, r.Next(3) == 0);
                long ringCap = (r.Next(3) == 0) ? Math.Max(256, total / (1 + r.Next(4))) : total + 10;
                bool progressive = r.Next(2) == 0;
                LiveEnvelopeIndex lei = Ingest(r, s, ringCap, progressive);
                long ringStart = Math.Max(0, total - ringCap);
                if (!progressive) lei.EvictBefore(ringStart);
                string inv = lei.CheckInvariants();
                if (inv != null) { failures++; if (firstFailure == null) firstFailure = "invariants: " + inv; continue; }
                for (int q = 0; q < 6; q++)
                {
                    int buckets = 2 + r.Next(r.Next(3) == 0 ? 2000 : 300);
                    double widthSamples = Math.Max(4.0, r.NextDouble() * (r.Next(4) == 0 ? total * 1.5 : total * 0.6));
                    double offs = r.Next(5) == 0 ? (r.NextDouble() - 0.3) * total * 0.5 : r.NextDouble() * 50.0;
                    FoldWindow w = MakeWindow(r, s, ringStart, buckets, widthSamples, offs);
                    bool anyL = LegacyFold(s, w, bMinL, bMaxL, bHasL);
                    bool anyI;
                    int ib;
                    bool ok = LeiFold(lei, s, w, bMinI, bMaxI, bHasI, raw, out anyI, out ib);
                    cases++;
                    if (!ok) { refused++; continue; }
                    usedBlocks += ib;
                    string why = Compare(w, anyL, bMinL, bMaxL, bHasL, anyI, bMinI, bMaxI, bHasI);
                    if (why != null)
                    {
                        failures++;
                        if (firstFailure == null)
                            firstFailure = "iter " + iter + " q " + q + " kind " + kind + " total " + total + " buckets " + buckets + ": " + why;
                    }
                }
            }
            SelfTestHost.Check(failures == 0, "LEI: " + cases + " random windows (multi-epoch, holes, rate changes, eviction) are EQUAL to the legacy fold in every bucket",
                firstFailure);
            SelfTestHost.Check(usedBlocks > 0, "LEI: the fuzz really exercised interior block summaries (" + usedBlocks + " blocks used, " + refused + " frames refused)");

            // T1b: GRID-ALIGNED windows — an integer stride, left on the sample grid, so bucket edges land
            // EXACTLY on samples (the epsilon law and LastIndexOfBucket's correction are decided here)
            {
                Random rg = new Random(283011);
                int gcases = 0, gfail = 0, grefused = 0;
                string gwhy = null;
                for (int iter = 0; iter < Math.Max(30, N); iter++)
                {
                    long total = 20000 + rg.Next(150000);
                    RecordedByteSource s = MakeStream(rg, total, rg.Next(9), false);
                    LiveEnvelopeIndex lei = Ingest(rg, s, total + 10, false);
                    for (int q = 0; q < 6; q++)
                    {
                        int stride = 2 + rg.Next(rg.Next(3) == 0 ? 400 : 60);
                        int buckets = 2 + rg.Next(300);
                        double width = (double)stride * buckets - 1.0;
                        if (width > total - 50) continue;
                        double offs = rg.Next(0, 2000);
                        FoldWindow w = MakeWindow(rg, s, 0, buckets, width, offs);
                        bool anyL = LegacyFold(s, w, bMinL, bMaxL, bHasL);
                        bool anyI; int ib;
                        bool ok = LeiFold(lei, s, w, bMinI, bMaxI, bHasI, raw, out anyI, out ib);
                        gcases++;
                        if (!ok) { grefused++; continue; }
                        string why = Compare(w, anyL, bMinL, bMaxL, bHasL, anyI, bMinI, bMaxI, bHasI);
                        if (why != null) { gfail++; if (gwhy == null) gwhy = "iter " + iter + " stride " + stride + " buckets " + buckets + ": " + why; }
                    }
                }
                SelfTestHost.Check(gfail == 0 && gcases > 0, "LEI: " + gcases + " grid-aligned windows (bucket edges exactly on samples) are EQUAL to the legacy fold", gwhy);
            }

            // T1e: NEAR-EDGE windows — left shifted by a tiny fraction of a bucket so grid samples sit just BELOW a
            // bucket edge (ratio = k - delta): the 1e-9 epsilon law decides which bucket they join
            {
                Random rn = new Random(283012);
                double[] deltas = new double[] { 1e-13, 1e-10, 5e-10, 2e-9, 1e-8, 1e-7, 5e-7, 2e-6, 1e-4 };
                int ncases = 0, nfail = 0;
                string nwhy = null;
                for (int iter = 0; iter < Math.Max(30, N / 2); iter++)
                {
                    long total = 30000 + rn.Next(100000);
                    RecordedByteSource s = MakeStream(rn, total, rn.Next(9), false);
                    LiveEnvelopeIndex lei = Ingest(rn, s, total + 10, false);
                    for (int q = 0; q < 12; q++)
                    {
                        int stride = 130 + rn.Next(500);                  // >= 2 blocks per bucket: interior blocks exist
                        int buckets = 2 + rn.Next(40);
                        double width = (double)stride * buckets - 1.0;
                        if (width > total - 100) continue;
                        double d = deltas[rn.Next(deltas.Length)] * (rn.Next(2) == 0 ? 1.0 : -1.0);
                        FoldWindow w0 = MakeWindow(rn, s, 0, buckets, width, rn.Next(0, 500));
                        double shift = d * w0.BucketSpan;
                        FoldWindow w = MakeWindowLR(s, 0, buckets, w0.Left + shift, w0.Right + shift);
                        bool anyL = LegacyFold(s, w, bMinL, bMaxL, bHasL);
                        bool anyI; int ib;
                        if (!LeiFold(lei, s, w, bMinI, bMaxI, bHasI, raw, out anyI, out ib)) continue;
                        ncases++;
                        string why = Compare(w, anyL, bMinL, bMaxL, bHasL, anyI, bMinI, bMaxI, bHasI);
                        if (why != null) { nfail++; if (nwhy == null) nwhy = "stride " + stride + " delta " + d + ": " + why; }
                    }
                }
                SelfTestHost.Check(nfail == 0 && ncases > 0, "LEI: " + ncases + " near-edge windows (samples a hair below a bucket edge) are EQUAL to the legacy fold", nwhy);
            }

            // T1f: LastIndexOfBucket is exact whatever the guess (the guess is a speed hint, never a truth)
            {
                Random rf = new Random(283013);
                bool ok = true;
                string why = null;
                for (int iter = 0; iter < 400 && ok; iter++)
                {
                    LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                    double dx = (1 + rf.Next(9)) * 1e-6;
                    double x0 = rf.NextDouble() * 3.0;
                    long es = rf.Next(1000);
                    int buckets = 2 + rf.Next(400);
                    long iLo = es + rf.Next(50);
                    long iHi = iLo + 1000 + rf.Next(200000);
                    double left = x0 + (iLo - es) * dx - rf.NextDouble() * dx;
                    double span = (iHi - iLo + 1) * dx / buckets;
                    lei.SetFoldContextForTest(es, x0, dx, left, span, buckets);
                    for (int q = 0; q < 8; q++)
                    {
                        int b = rf.Next(buckets - 1);
                        long brute = FullScanLast(lei, b, iLo, iHi);
                        for (int off = -7; off <= 7; off += 3)
                        {
                            long got = lei.LastIndexOfBucketWithGuess(b, iLo, iHi, brute + off + (off == 7 ? 4000 : 0));
                            if (got != brute) { ok = false; why = "b " + b + " guess off " + off + ": " + got + " vs " + brute; break; }
                        }
                        if (!ok) break;
                    }
                }
                SelfTestHost.Check(ok, "LEI: the bucket-end search returns the exact last index of a bucket for any starting guess", why);
            }

            // T1c: the window-edge HAIR — left/right a few ulps inside a sample, block boundary on the edge sample:
            // the legacy filter drops that sample, so the block that owns it must be folded RAW
            {
                bool ok = true;
                string why = null;
                for (int m = 3; m < 40 && ok; m++)
                {
                    int total = 64 * 260;
                    double[] all = new double[total];
                    for (int i = 0; i < total; i++) all[i] = 0.5;
                    long kL = 64L * m;                  // a block starts here
                    long kR = 64L * (m + 150) + 63;     // a block ends here
                    all[kL] = 9999.0;
                    all[kR] = -9999.0;
                    RecordedByteSource s = new RecordedByteSource
                    {
                        Epochs = new Ep[] { new Ep { Start = 0, X0 = 0.25, Dx = 3e-6 } },
                        All = all,
                        Total = total
                    };
                    LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                    lei.Append(all, 0, total, 0);
                    double xl = 0.25 + kL * 3e-6;
                    double xr = 0.25 + kR * 3e-6;
                    double left = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(xl) + 3);
                    double right = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(xr) - 3);
                    FoldWindow w = MakeWindowLR(s, 0, 2 + (m % 3), left, right);   // few buckets: stride >> BlockSize, so blocks are INTERIOR
                    bool anyL = LegacyFold(s, w, bMinL, bMaxL, bHasL);
                    bool anyI; int ib;
                    if (!LeiFold(lei, s, w, bMinI, bMaxI, bHasI, raw, out anyI, out ib)) { ok = false; why = "refused"; break; }
                    why = Compare(w, anyL, bMinL, bMaxL, bHasL, anyI, bMinI, bMaxI, bHasI);
                    if (why != null) ok = false;
                    // and the legacy fold really dropped both hair-edge samples (the premise of the test)
                    double lmax = double.NegativeInfinity, lmin = double.PositiveInfinity;
                    for (int b = 0; b < w.Buckets; b++) if (bHasL[b]) { if (bMaxL[b] > lmax) lmax = bMaxL[b]; if (bMinL[b] < lmin) lmin = bMinL[b]; }
                    if (lmax > 9000.0 || lmin < -9000.0) { ok = false; why = "premise: the legacy fold kept a hair-edge sample"; }
                }
                SelfTestHost.Check(ok, "LEI: a sample the legacy window filter drops at a block boundary is dropped by the index path too", why);
            }

            // T1d: an index that LAGS the window (missing the newest samples) is refused, never silently short
            {
                double[] d = new double[100000];
                for (int i = 0; i < d.Length; i++) d[i] = 0.25;
                LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                lei.Append(d, 0, 60000, 0);
                LeiRawRanges rr = new LeiRawRanges();
                bool any = false; int ib;
                double[] mn = new double[64], mx = new double[64]; bool[] has = new bool[64];
                bool lagging = lei.FoldEpoch(10000, 90000, 0, 0.0, 1e-6, 0.01, 0.00125, 64, mn, mx, has, rr, ref any, out ib);
                SelfTestHost.Check(!lagging, "LEI: a window reaching past the newest indexed sample is refused (the missing tail is never dropped silently)");
            }

            // T4b: blocks never span an epoch; eviction bound; raw ranges keep their epoch tag
            {
                double[] d = new double[400];
                LiveEnvelopeIndex a = new LiveEnvelopeIndex();
                a.Append(d, 0, 10, 0);
                a.Seal();
                a.Append(d, 0, 10, 10);
                LiveEnvelopeIndex b = new LiveEnvelopeIndex();
                b.Append(d, 0, 10, 0);
                b.Append(d, 0, 10, 10);
                SelfTestHost.Check(a.BlockCount == 2 && b.BlockCount == 1, "LEI: Seal() starts a new block (a block never spans an epoch)");
                LiveEnvelopeIndex e = new LiveEnvelopeIndex();
                e.Append(d, 0, 400, 0);
                e.EvictBefore(300);
                SelfTestHost.Check(e.FirstHeldIndex > 300 - LiveEnvelopeIndex.BlockSize && e.FirstHeldIndex <= 300,
                    "LEI: eviction drops every block wholly before the ring's oldest sample and keeps at most the straddler");
                LiveEnvelopeIndex e2 = new LiveEnvelopeIndex();
                e2.Append(d, 0, 400, 0);
                e2.EvictBefore(256);                                  // exactly on a block boundary: [192..255] is wholly gone
                SelfTestHost.Check(e2.FirstHeldIndex == 256, "LEI: a block ending exactly at the ring's oldest sample is dropped");
                LiveEnvelopeIndex g = new LiveEnvelopeIndex();
                g.Append(d, 0, 100, 0);
                g.Append(d, 0, 10, 5000);                             // a gap (an over-capacity chunk's skipped head)
                SelfTestHost.Check(g.NextIndex == 5010 && g.BlockCount == 3 && g.CheckInvariants() == null,
                    "LEI: a gap seals the open block and continues at the new index");
                LeiRawRanges rr = new LeiRawRanges();
                rr.CurrentTag = 0; rr.Add(0, 10);
                rr.CurrentTag = 1; rr.Add(10, 10);
                SelfTestHost.Check(rr.N == 2 && rr.Tag[0] == 0 && rr.Tag[1] == 1, "LEI: adjacent raw ranges of different epochs are never merged");
            }

            // T2: the global extrema of a frame equal the in-window extrema (the Y auto-range contract)
            {
                Random r2 = new Random(283002);
                bool ok = true;
                for (int iter = 0; iter < Math.Max(20, N / 5) && ok; iter++)
                {
                    RecordedByteSource s = MakeStream(r2, 30000 + r2.Next(100000), r2.Next(9), false);
                    LiveEnvelopeIndex lei = Ingest(r2, s, s.Total + 10, false);
                    FoldWindow w = MakeWindow(r2, s, 0, 200 + r2.Next(800), s.Total * (0.2 + r2.NextDouble() * 0.7), r2.NextDouble() * 20);
                    bool any; int ib;
                    if (!LeiFold(lei, s, w, bMinI, bMaxI, bHasI, raw, out any, out ib)) continue;
                    double gMin = double.PositiveInfinity, gMax = double.NegativeInfinity;
                    for (int b = 0; b < w.Buckets; b++)
                    {
                        if (!bHasI[b]) continue;
                        if (bMinI[b] < gMin) gMin = bMinI[b];
                        if (bMaxI[b] > gMax) gMax = bMaxI[b];
                    }
                    double eMin = double.PositiveInfinity, eMax = double.NegativeInfinity;
                    for (int ei = 0; ei < s.Epochs.Length; ei++)
                    {
                        if (w.EHi[ei] < w.ELo[ei]) continue;
                        Ep ep = s.Epochs[ei];
                        for (long g = w.ELo[ei]; g <= w.EHi[ei]; g++)
                        {
                            double xv = ep.X0 + (g - ep.Start) * ep.Dx;
                            if (xv < w.Left || xv > w.Right) continue;
                            double v = s.All[g];
                            if (v < eMin) eMin = v;
                            if (v > eMax) eMax = v;
                        }
                    }
                    if (any && (gMin != eMin || gMax != eMax)) ok = false;
                }
                SelfTestHost.Check(ok, "LEI: every frame's global min/max equals the window's true extrema (Y auto-range contract)");
            }

            // T3: conservation + structure under a random append/seal/evict/reset sequence
            {
                Random r3 = new Random(283003);
                LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                double[] buf = new double[5000];
                for (int i = 0; i < buf.Length; i++) buf[i] = r3.NextDouble();
                long next = 0;
                bool ok = true;
                string why = null;
                for (int step = 0; step < 4000 && ok; step++)
                {
                    int op = r3.Next(20);
                    if (op < 13)
                    {
                        int n = 1 + r3.Next(r3.Next(5) == 0 ? 4000 : 200);
                        lei.Append(buf, 0, n, next);
                        next += n;
                    }
                    else if (op < 15) lei.Seal();
                    else if (op < 18) lei.EvictBefore(Math.Max(0, next - r3.Next(20000)));
                    else if (op == 18) { next += r3.Next(3000); }     // a gap (an over-capacity chunk's skipped head)
                    else if (r3.Next(30) == 0) { lei.Reset(); next = r3.Next(1000); }
                    string inv = lei.CheckInvariants();
                    if (inv != null) { ok = false; why = "step " + step + ": " + inv; }
                }
                SelfTestHost.Check(ok, "LEI: conservation (appended - evicted == held) and block structure hold under random append/seal/evict/gap/reset", why);
            }

            // T5: a non-finite sample refuses the frame (legacy owns NaN semantics), and recovers once evicted / outside
            {
                double[] all = new double[200000];
                Random r5 = new Random(283005);
                for (int i = 0; i < all.Length; i++) all[i] = r5.NextDouble();
                int bad = 120000;
                all[bad] = double.NaN;
                RecordedByteSource s = new RecordedByteSource
                {
                    Epochs = new Ep[] { new Ep { Start = 0, X0 = 0.0, Dx = 1e-6 } },
                    All = all,
                    Total = all.Length
                };
                LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                lei.Append(all, 0, all.Length, 0);
                bool any; int ib;
                FoldWindow wIn = MakeWindow(r5, s, 0, 500, 150000, 0);     // contains the NaN
                bool refusedIn = !LeiFold(lei, s, wIn, bMinI, bMaxI, bHasI, raw, out any, out ib);
                FoldWindow wOut = MakeWindow(r5, s, 0, 500, 50000, 0);     // the newest 50k: the NaN is outside
                bool answeredOut = LeiFold(lei, s, wOut, bMinI, bMaxI, bHasI, raw, out any, out ib);
                bool exactOut = false;
                if (answeredOut)
                {
                    bool anyL = LegacyFold(s, wOut, bMinL, bMaxL, bHasL);
                    exactOut = Compare(wOut, anyL, bMinL, bMaxL, bHasL, any, bMinI, bMaxI, bHasI) == null;
                }
                // NaN sample evicted -> its block is dropped -> the index answers the formerly refused window again
                lei.EvictBefore(bad + 200);
                FoldWindow wAfter = MakeWindow(r5, s, bad + 200, 500, 70000, 0);
                bool answeredAfter = LeiFold(lei, s, wAfter, bMinI, bMaxI, bHasI, raw, out any, out ib);
                SelfTestHost.Check(refusedIn, "LEI: a window containing a NaN sample is REFUSED (the legacy loop owns NaN-first semantics)");
                SelfTestHost.Check(answeredOut && exactOut, "LEI: a window clear of the NaN is answered and exact");
                SelfTestHost.Check(answeredAfter, "LEI: once the NaN block is evicted the index answers again");
            }

            // T6: lifecycle — reset, generation, coverage gaps, growth without Reserve
            {
                LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                double[] d = new double[300000];
                Random r6 = new Random(283006);
                for (int i = 0; i < d.Length; i++) d[i] = r6.NextDouble();
                long gen0 = lei.Generation;
                lei.Append(d, 0, d.Length, 0);                         // 4688 blocks: grows the 256-entry table several times
                SelfTestHost.Check(lei.TableGrowCount > 0 && lei.CheckInvariants() == null, "LEI: the block table grows on demand and stays consistent");
                bool any; int ib;
                bool[] has = new bool[64]; double[] mn = new double[64], mx = new double[64];
                // a window that spans a coverage gap is refused
                LiveEnvelopeIndex gap = new LiveEnvelopeIndex();
                gap.Append(d, 0, 10000, 0);
                gap.Append(d, 0, 10000, 50000);                        // indices 10000..49999 never reached the index
                LeiRawRanges rr = new LeiRawRanges();
                bool spans = gap.FoldEpoch(5000, 55000, 0, 0.0, 1e-6, 0.005, 0.0008, 64, mn, mx, has, rr, ref ParamAny, out ib);
                bool after = gap.FoldEpoch(51000, 59000, 0, 0.0, 1e-6, 0.051, 0.000125, 64, mn, mx, has, rr, ref ParamAny, out ib);
                SelfTestHost.Check(!spans, "LEI: a window spanning a coverage gap is refused (never guessed)");
                SelfTestHost.Check(after, "LEI: a window wholly after the gap is answered");
                lei.Reset();
                SelfTestHost.Check(lei.Generation == gen0 + 1 && lei.BlockCount == 0 && lei.HeldSamples == 0,
                    "LEI: Reset advances the generation and empties the table");
                any = false;
                SelfTestHost.Check(!lei.FoldEpoch(0, 1000, 0, 0.0, 1e-6, 0.0, 1e-4, 8, mn, mx, has, rr, ref any, out ib),
                    "LEI: a reset index refuses every window (the caller runs legacy)");
                bool threw = false;
                lei.Append(d, 0, 100, 5000);
                try { lei.Append(d, 0, 100, 10); } catch (ArgumentException) { threw = true; }
                SelfTestHost.Check(threw, "LEI: a backward chunk is a caller bug and throws (the chart drops it before the ring write)");
            }

            // T7: the oscilloscope-critical test — a single-sample spike is NEVER lost
            {
                Random r7 = new Random(283007);
                bool ok = true;
                for (int iter = 0; iter < Math.Max(40, N / 4) && ok; iter++)
                {
                    long total = 100000 + r7.Next(200000);
                    double[] all = new double[total];
                    for (int i = 0; i < all.Length; i++) all[i] = r7.NextDouble() * 0.01;
                    long at = 1000 + r7.Next((int)total - 2000);
                    double spike = (r7.Next(2) == 0) ? 7777.0 : -7777.0;
                    all[at] = spike;
                    RecordedByteSource s = new RecordedByteSource
                    {
                        Epochs = new Ep[] { new Ep { Start = 0, X0 = 0.0, Dx = 1e-6 } },
                        All = all,
                        Total = total
                    };
                    LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                    lei.Reserve(total);
                    lei.Append(all, 0, all.Length, 0);
                    FoldWindow w = MakeWindow(r7, s, 0, 100 + r7.Next(1400), total + 10, 0);   // the whole stream
                    bool any; int ib;
                    if (!LeiFold(lei, s, w, bMinI, bMaxI, bHasI, raw, out any, out ib)) { ok = false; break; }
                    bool seen = false;
                    for (int b = 0; b < w.Buckets && !seen; b++)
                    {
                        if (!bHasI[b]) continue;
                        if (spike > 0 ? bMaxI[b] == spike : bMinI[b] == spike) seen = true;
                    }
                    if (!seen) ok = false;
                }
                SelfTestHost.Check(ok, "LEI: an injected single-sample spike is present in the envelope for every position and bucket count");
            }

            // T9: the cost claim — the index touches a tiny fraction of a large window's samples
            {
                int total = 4000000;
                double[] all = new double[total];
                Random r9 = new Random(283009);
                for (int i = 0; i < all.Length; i++) all[i] = r9.NextDouble();
                RecordedByteSource s = new RecordedByteSource
                {
                    Epochs = new Ep[] { new Ep { Start = 0, X0 = 0.0, Dx = 1e-6 } },
                    All = all,
                    Total = total
                };
                LiveEnvelopeIndex lei = new LiveEnvelopeIndex();
                lei.Reserve(total);
                lei.Append(all, 0, total, 0);
                FoldWindow w = MakeWindow(r9, s, 0, 1500, 3500000, 0);
                bool any; int ib;
                bool ok = LeiFold(lei, s, w, bMinI, bMaxI, bHasI, raw, out any, out ib);
                SelfTestHost.Check(ok && raw.TotalSamples < 3500000 / 20,
                    "LEI: a 3.5 M-sample window needs raw folding for < 5% of its samples (" + (ok ? raw.TotalSamples.ToString() : "refused") + " raw)");
            }
        }

        private static bool ParamAny;

        // the last g in [lo, hi] with BucketOf(g) <= b, by binary search over the monotone bucket function
        private static long FullScanLast(LiveEnvelopeIndex lei, int b, long lo, long hi)
        {
            long a = lo - 1, z = hi;                  // invariant: BucketOf(a) <= b (or a = lo-1), answer in [a, z]
            while (a < z)
            {
                long mid = a + (z - a + 1) / 2;
                if (lei.BucketOfForTest(mid) <= b) a = mid; else z = mid - 1;
            }
            return a;
        }

        /// <summary>Fuzz size: the shipped run is quick; the sandbox harness raises it.</summary>
        internal static int FuzzCases = 120;
    }
}
