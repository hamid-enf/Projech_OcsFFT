// Pure display adapter tests: no Windows, chart rendering, device or timing proof.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

internal static partial class Program
{
    private static void LogicSliceTests()
    {
        uint[] words = { 0, 5, 4, 0, 0x45, 0x40, 5, 1, 0x45, 0 };
        int[] explicitSeams = { 5, 3, 3, 0, 100 };
        var s = NativeLogicSlice.FromVisibleWords(words, 1000, 7, 0x45, 4, 2, explicitSeams, .001, .008);
        bool exact = s.FirstSampleIndex == 1 && s.SampleCount == 8 && s.LaneCount == 3
            && s.Document.SeriesAt(0).Name == "D0" && s.Document.SeriesAt(1).Name == "D2"
            && s.Document.SeriesAt(2).Name == "D6";
        int[] ids = { 0, 2, 6 };
        if (s.LaneCount == ids.Length)
            for (int lane = 0; lane < ids.Length; lane++) for (int i = 0; i < s.SampleCount; i++)
            {
                var t = s.Document.SeriesAt(lane).Trace;
                exact &= t.XAt(i) == (i + 1) / 1000.0 && t.YAt(i) == ((words[i + 1] >> ids[lane]) & 1u)
                    && t.BreakBefore(i) == (i + 1 == 3 || i + 1 == 5);
            }
        Check(exact, "LA sparse authorized lanes preserve filtered bits, exact source times, and explicit seams");
        Check(s.RecordBreaks == 2, "LA internal seam count is unique across lanes and ignores duplicate or out-of-view markers");
        if (s.LaneCount != ids.Length) return; // keep malformed mutants a named failure, not a probe crash
        words[1] = 0; explicitSeams[0] = 4;
        Check(s.Document.SeriesAt(0).Trace.YAt(0) == 1 && s.Document.SeriesAt(0).Trace.BreakBefore(4),
            "LA snapshot owns words and seam markers independently of later edits");
        var uniform = NativeLogicSlice.FromVisibleWords(words, 1000, 7, 1, 4, 2, null, 0, .009);
        bool uniformOk = true;
        for (int i = 0; i < 10; i++)
            uniformOk &= uniform.Document.SeriesAt(0).Trace.BreakBefore(i) == (i == 2 || i == 6);
        Check(uniformOk, "uniform burst length and nonzero offset produce exact seam breaks");
        var empty = NativeLogicSlice.FromVisibleWords(words, 1000, 7, 1, 4, 2, new int[0], 0, .009);
        bool emptyOk = true; for (int i = 0; i < 10; i++) emptyOk &= !empty.Document.SeriesAt(0).Trace.BreakBefore(i);
        Check(emptyOk, "explicit empty seams override uniform metadata rather than inventing breaks");
        Check(uniform.RecordBreaks == 2 && empty.RecordBreaks == 0,
            "LA seam count respects uniform metadata and explicit empty override");
        // The native output adapter also serves rolling displays, where
        // supplied sample zero is NOT time zero. The original overload must
        // remain zero-origin; the offset overload must search, plot and
        // break at the same shifted coordinates without moving seam indices.
        var shiftedTime = NativeLogicSlice.FromVisibleWords(words, 1000, 7, 1,
            0, 0, new[] { 5 }, 2.502, 2.507, 2.5);
        NativeTrace shiftedTrace = shiftedTime.Document.SeriesAt(0).Trace;
        double shiftedEdge;
        Check(shiftedTime.FirstSampleIndex == 2 && shiftedTime.SampleCount == 6
            && shiftedTrace.XAt(0) == 2.502 && shiftedTrace.XAt(5) == 2.507
            && shiftedTime.RecordBreaks == 1 && shiftedTrace.BreakBefore(3)
            && !NativeDigitalEdges.TryNearest(shiftedTrace, 2.505, 1e-12, out shiftedEdge),
            "LA rolling native trace uses t0 for selection and X but never invents an edge across a seam");
        Check(Throws(delegate { NativeLogicSlice.FromVisibleWords(words, 1000, 7,
            1, 0, 0, null, 2.5, 2.509, double.NaN); }),
            "LA rolling native trace refuses an invalid time origin");
        uint[] edgeWords = { 0, 0, 1, 1, 1, 0, 0, 1, 1 };
        var seam = NativeLogicSlice.FromVisibleWords(edgeWords, 1000, 1, 1, 0, 0, new[] { 2, 5 }, 0, .008);
        double edge;
        Check(!NativeDigitalEdges.TryNearest(seam.Document.SeriesAt(0).Trace, .002, .00001, out edge)
            && !NativeDigitalEdges.TryNearest(seam.Document.SeriesAt(0).Trace, .005, .00001, out edge)
            && NativeDigitalEdges.TryNearest(seam.Document.SeriesAt(0).Trace, .007, .00001, out edge) && edge == .007,
            "LA seam transitions never become digital edges while a real in-burst edge remains");
        var segments = NativeProjection.Build(seam.Document.SeriesAt(0).Trace, seam.Document.Fit);
        bool noBridge = true;
        foreach (var segment in segments)
            if ((segment.X0 < .25 && segment.X1 > .25) || (segment.X0 < .625 && segment.X1 > .625)) noBridge = false;
        Check(noBridge, "LA drawing never bridges a seam or invents a cross-burst edge");
        var maxWords = new uint[9000];
        Check(NativeLogicSlice.FromVisibleWords(maxWords, 1, 1, 1, 0, 0, null, 0, 8191).SampleCount == 8192
            && Throws(delegate { NativeLogicSlice.FromVisibleWords(maxWords, 1, 1, 1, 0, 0, null, 0, 8192); }),
            "LA 8192 visible sample limit refuses rather than crops the next sample");
        // Edge-only LOD: source indices, rather than pixel bins, own every
        // transition and every seam. Even an unchanged level at a seam
        // must have two anchors to prevent a false horizontal bridge.
        uint[] longWords = new uint[30000];
        longWords[8000] = 1; // changed level exactly ON a seam: not an edge
        for (int i = 12000; i < 12002; i++) longWords[i] = 1;
        for (int i = 25000; i < 30000; i++) longWords[i] = 2;
        int[] longSeams = { 26000, 8000, 8000, 27000, 1, 99999 };
        var lod = NativeLogicSlice.FromVisibleWordsEdgePreserving(longWords, 1000, 2, 3,
            0, 0, longSeams, 5.0, 34.999, 5.0);
        var lodTrace = lod.Document.SeriesAt(0).Trace;
        var expectedPoints = new[] { 0, 1, 7999, 8000, 8001, 11999, 12000, 12001, 12002,
            24999, 25000, 25999, 26000, 26999, 27000, 29999 };
        bool lodExact = lod.SampleCount == 30000 && lod.RecordBreaks == 4
            && lodTrace.Count == expectedPoints.Length;
        if (lodTrace.Count == expectedPoints.Length)
            for (int j = 0; j < expectedPoints.Length; j++)
            {
                int index = expectedPoints[j];
                lodExact &= lodTrace.XAt(j) == 5.0 + index / 1000.0
                    && lodTrace.YAt(j) == (longWords[index] & 1u)
                    && lod.Document.SeriesAt(1).Trace.YAt(j) == ((longWords[index] >> 1) & 1u)
                    && lodTrace.BreakBefore(j) == (index == 1 || index == 8000 || index == 26000 || index == 27000);
            }
        // The seam at 1 is also mandatory even if the view starts at 0.
        // It is explicitly present in the oracle, not an optional marker.
        Check(lodExact, "LA LOD retains exact source timestamps, both sides of every edge and seam, and counts raw visible samples");
        double lodEdge;
        Check(!NativeDigitalEdges.TryNearest(lodTrace, 13, 1e-10, out lodEdge)
            && !NativeDigitalEdges.TryNearestCovered(lodTrace, 12.9995, 0.01, 5, 34.999, out lodEdge)
            && NativeDigitalEdges.TryNearest(lodTrace, 17, 1e-10, out lodEdge) && lodEdge == 17,
            "LA LOD refuses seam edge and covered-cursor snap, and retains two-sample pulse at its actual time");
        bool lodNoBridge = true;
        double seamMid = (12.9995 - lod.Document.Fit.XMin) / lod.Document.Fit.XSpan;
        foreach (var segment in NativeProjection.Build(lodTrace, lod.Document.Fit))
            if (segment.X0 < seamMid && segment.X1 > seamMid) lodNoBridge = false;
        Check(lodNoBridge, "LA LOD projection does not connect the two sides of a real capture seam");
        uint[] dense = new uint[10000];
        for (int i = 0; i < dense.Length; i++) dense[i] = (uint)(i & 1);
        // Summary mode represents dense edges as AMBIGUITY, never as a
        // fake waveform: each counted transition has a source index/bin.
        var density = NativeLogicDensityProjection.Build(dense, 0, dense.Length,
            1, 1, 0, 0, new[] { 5000, 5000 }, 10);
        int counted = 0, breaks = 0;
        bool binsExact = density.BinCount == 10 && density.After == dense.Length;
        for (int b = 0; b < density.BinCount; b++)
        {
            var bin = density.BinAt(b);
            counted += bin.EdgesForLane(0);
            breaks += bin.SeamCount;
            binsExact &= bin.First == b * 1000 && bin.After == (b + 1) * 1000 && bin.Ambiguous;
        }
        Check(binsExact && counted == dense.Length - 2 && breaks == 1
            && density.BinAt(5).SeamCount == 1,
            "LA dense overview counts every transition and boundary seam but exposes ambiguity, not invented step times");
        var pixels = NativeLogicDensityProjection.CollapseForDisplay(density, 3);
        int pixelEdges = 0, pixelSeams = 0;
        for (int c = 0; c < pixels.BinCount; c++)
        { pixelEdges += pixels.BinAt(c).EdgesForLane(0); pixelSeams += pixels.BinAt(c).SeamCount; }
        Check(pixels.BinCount == 3 && pixelEdges == counted && pixelSeams == breaks
            && pixels.BinAt(1).SeamCount == 1 && pixels.BinAt(1).Ambiguous,
            "LA subpixel aggregation preserves ALL transition and seam evidence instead of painting it over");
        var visibleDensity = NativeLogicDensityProjection.BuildVisible(dense, 1000, 1, 1,
            0, 0, new[] { 5000 }, 2.0, 7.999, 2048);
        int visibleEdges = 0, visibleSeams = 0;
        for (int b = 0; b < visibleDensity.BinCount; b++)
        {
            visibleEdges += visibleDensity.BinAt(b).EdgesForLane(0);
            visibleSeams += visibleDensity.BinAt(b).SeamCount;
        }
        Check(visibleDensity.First == 2000 && visibleDensity.After == 8000
            && visibleEdges == 5998 && visibleSeams == 1,
            "LA dense viewport keeps every source transition count and internal break across 6000 samples");
        var clean = NativeLogicDensityProjection.Build(new uint[10000], 0, 10000,
            1, 1, 4, 0, new int[0], 10);
        Check(!clean.BinAt(5).Ambiguous && clean.BinAt(5).SeamCount == 0
            && Throws(delegate { NativeLogicDensityProjection.Build(dense, 0, 10000,
                1, 1, 0, 0, null, 2049); }),
            "LA overview explicit empty seams override uniform breaks; bins are bounded");
        uint[] maskedWords = { 0, 2, 0, 2, 0, 2 };
        var masked = NativeLogicDensityProjection.Build(maskedWords, 1, 4,
            2, 1, 0, 0, new[] { 3 }, 2);
        Check(masked.BinAt(0).First == 1 && masked.BinAt(1).After == 5
            && masked.BinAt(0).EdgesForLane(0) == 0
            && masked.BinAt(1).EdgesForLane(0) == 0
            && masked.BinAt(1).SeamCount == 1 && masked.BinAt(1).Ambiguous,
            "LA density respects lane authorization, shifted indices and same-level seam ambiguity");
        uint[] sparseMaskWords = { 0u, 0x81u, 0x83u, 0x82u, 0x83u };
        var sparseMaskDensity = NativeLogicDensityProjection.Build(sparseMaskWords, 0, 5,
            8, 0x81u, 0, 0, new[] { 3 }, 1);
        Check(sparseMaskDensity.BinAt(0).EdgesForLane(0) == 2
            && sparseMaskDensity.BinAt(0).EdgesForLane(7) == 1
            && sparseMaskDensity.BinAt(0).EdgesForLane(1) == 0
            && sparseMaskDensity.BinAt(0).SeamCount == 1,
            "MSO dense projection scans only selected lanes and still counts distant bits and seams exactly");
        Check(Throws(delegate { NativeLogicSlice.FromVisibleWordsEdgePreserving(dense, 1000,
            1, 1, 0, 0, null, 0, 9.999, 0); })
            && Throws(delegate { NativeLogicSlice.FromVisibleWordsEdgePreserving(new uint[10000], 1000,
                1, 1, 2, 0, null, 0, 9.999, 0); }),
            "LA LOD refuses oversized edge or seam counts rather than silently dropping them");
        bool lodOracle = true;
        var lodRandom = new Random(22144);
        for (int trial = 0; trial < 40; trial++)
        {
            var input = new uint[9000 + trial * 73];
            uint level = 0;
            for (int i = 0; i < input.Length; i++)
            {
                if (i > 0 && lodRandom.Next(0, 170) == 0)
                    level ^= (uint)(1 << lodRandom.Next(0, 3));
                input[i] = level;
            }
            int[] boundaries = trial % 2 == 0 ? new[] { 19, input.Length / 2,
                input.Length / 2, input.Length - 1 } : null;
            int segment = trial % 2 == 0 ? 7 : 611;
            var projected = NativeLogicSlice.FromVisibleWordsEdgePreserving(input, 1000, 3, 5,
                segment, 3, boundaries, 4, 4 + (input.Length - 1) / 1000.0, 4);
            var trace = projected.Document.SeriesAt(0).Trace;
            var anchors = new List<int> { 0 };
            int seamCount = 0;
            for (int i = 1; i < input.Length; i++)
            {
                bool isSeam = boundaries == null ? (i + 3) % segment == 0
                    : Array.IndexOf(boundaries, i) >= 0;
                if (isSeam) seamCount++;
                if (isSeam || ((input[i] ^ input[i - 1]) & 5u) != 0)
                {
                    if (anchors[anchors.Count - 1] != i - 1) anchors.Add(i - 1);
                    anchors.Add(i);
                }
            }
            if (anchors[anchors.Count - 1] != input.Length - 1) anchors.Add(input.Length - 1);
            lodOracle &= projected.SampleCount == input.Length && projected.RecordBreaks == seamCount
                && trace.Count == anchors.Count;
            if (trace.Count == anchors.Count)
                for (int j = 0; j < anchors.Count; j++)
                {
                    int source = anchors[j];
                    bool isSeam = j > 0 && (boundaries == null ? (source + 3) % segment == 0
                        : Array.IndexOf(boundaries, source) >= 0);
                    lodOracle &= trace.XAt(j) == 4 + source / 1000.0
                        && trace.YAt(j) == (input[source] & 1u)
                        && projected.Document.SeriesAt(1).Trace.YAt(j) == ((input[source] >> 2) & 1u)
                        && trace.BreakBefore(j) == isSeam;
                }
        }
        Check(lodOracle, "40 long LA LOD windows preserve all authorized transitions and capture breaks at original indices");
        Check(Throws(delegate { NativeLogicSlice.FromVisibleWords(words, 1, 7, 0, 0, 0, null, 0, 8); })
            && Throws(delegate { NativeLogicSlice.FromVisibleWords(words, 1, 7, 0x80, 0, 0, null, 0, 8); })
            && Throws(delegate { NativeLogicSlice.FromVisibleWords(words, 1, 17, 1, 0, 0, null, 0, 8); })
            && Throws(delegate { NativeLogicSlice.FromVisibleWords(words, 1, 7, 1, -1, 0, null, 0, 8); })
            && Throws(delegate { NativeLogicSlice.FromVisibleWords(words, double.NaN, 7, 1, 0, 0, null, 0, 8); }),
            "LA refuses empty/out-of-capture masks, bad width, untrusted metadata and invalid rate");
        Check(Throws(delegate { NativeLogicSlice.FromVisibleWords(words, 1, 1, 1, 0, 0, null, 1.1, 2.1); })
            && Throws(delegate { NativeLogicSlice.FromVisibleWords(words, 1, 1, 1, 0, 0, null, 4, 2); }),
            "LA refuses fewer than two selected samples and inverted viewports");
        bool oracle = true; var random = new Random(22143);
        for (int trial = 0; trial < 400; trial++)
        {
            int n = random.Next(10, 500), len = random.Next(0, 35), off = random.Next(-90, 90);
            var input = new uint[n]; for (int i = 0; i < n; i++) input[i] = (uint)random.Next(0, 65536);
            int from = random.Next(0, n - 2), to = random.Next(from + 1, n);
            int[] starts = trial % 3 == 0 ? new int[] { random.Next(0,n), random.Next(0,n), random.Next(0,n) }
                : trial % 3 == 1 ? new int[0] : null;
            var expected = LogicFilter.BuildSeamIndexArray(n, len, off, starts);
            var snap = NativeLogicSlice.FromVisibleWords(input, 4096, 16, 0x9002, len, off, starts, from / 4096.0, to / 4096.0);
            var trace = snap.Document.SeriesAt(0).Trace;
            oracle &= snap.FirstSampleIndex == from && snap.SampleCount == to - from + 1
                && snap.LaneCount == 3 && snap.Document.SeriesAt(0).Name == "D1"
                && snap.Document.SeriesAt(1).Name == "D12" && snap.Document.SeriesAt(2).Name == "D15";
            int expectedInternal = 0;
            for (int i = 1; i < snap.SampleCount; i++)
            {
                bool expectedBreak = Array.IndexOf(expected, from + i) >= 0;
                if (expectedBreak) expectedInternal++;
                oracle &= trace.BreakBefore(i) == expectedBreak;
            }
            oracle &= snap.RecordBreaks == expectedInternal;
        }
        Check(oracle, "400 LA slices match independent Core seam metadata including sparse 16-lane maps");
        SpiNativeEdgeIntegration();
    }

    // Independently authored SPI levels, no encoder. These four cases verify
    // the actual decoder and native edge lookup share real sample edges. This
    // is not a hardware/throughput or external protocol-conformance claim.
    private static void SpiNativeEdgeIntegration()
    {
        const double fs = 20000000.0;
        bool ordinary = true, discontinuous = true;
        for (int mode = 0; mode < 4; mode++)
        {
            int cpol = mode >> 1, cpha = mode & 1;
            var raw = new List<uint>(); var sampleEdges = new List<int>();
            Action<int, int, int, int> emit = delegate(int clock, int data, int cs, int n)
            {
                uint value = (uint)(clock | (data << 1) | (cs << 3));
                for (int i = 0; i < n; i++) raw.Add(value);
            };
            emit(cpol, 0, 1, 5); emit(cpol, 0, 0, 5);
            for (int bit = 7; bit >= 0; bit--)
            {
                int value = (0xA5 >> bit) & 1;
                emit(cpol, value, 0, 3);
                if (cpha == 0) sampleEdges.Add(raw.Count);
                emit(1 - cpol, value, 0, 3);
                if (cpha == 1) sampleEdges.Add(raw.Count);
                emit(cpol, value, 0, 3);
            }
            emit(cpol, 0, 1, 5);
            uint[] words = raw.ToArray();
            var cfg = new DecoderConfig(); cfg.MapPin("sclk", 0); cfg.MapPin("mosi", 1); cfg.MapPin("cs", 3);
            cfg.SetOption("cpol", cpol.ToString(CultureInfo.InvariantCulture));
            cfg.SetOption("cpha", cpha.ToString(CultureInfo.InvariantCulture));
            var result = new SpiDecoder().Decode(new LogicCapture(words, fs, 4), cfg);
            var view = NativeLogicSlice.FromVisibleWords(words, fs, 4, 0x0b, 0, 0, null, 0, (words.Length - 1) / fs);
            var clockTrace = view.Document.SeriesAt(0).Trace;
            var dataTrace = view.Document.SeriesAt(1).Trace;
            ordinary &= result.Error == null && result.Rows.Count == 1 && result.Rows[0].Text.StartsWith("0xA5", StringComparison.Ordinal)
                && view.Document.SeriesAt(2).Name == "D3";
            for (int i = 0; i < sampleEdges.Count; i++)
            {
                double found;
                ordinary &= NativeDigitalEdges.TryNearest(clockTrace, sampleEdges[i] / fs, 1e-12, out found)
                    && found == sampleEdges[i] / fs && dataTrace.YAt(sampleEdges[i]) == ((0xA5 >> (7 - i)) & 1);
            }
            int seamAt = sampleEdges[3];
            var gapCapture = new LogicCapture(words, fs, 4) { SegmentStarts = new[] { seamAt } };
            var gapResult = new SpiDecoder().Decode(gapCapture, cfg);
            var gapView = NativeLogicSlice.FromVisibleWords(words, fs, 4, 0x0b, 0, 0, new[] { seamAt }, 0, (words.Length - 1) / fs);
            double falseEdge;
            discontinuous &= gapResult.Error == null && gapResult.Rows.Count == 0
                && gapView.Document.SeriesAt(0).Trace.BreakBefore(seamAt)
                && !NativeDigitalEdges.TryNearest(gapView.Document.SeriesAt(0).Trace, seamAt / fs, 1e-12, out falseEdge);
        }
        Check(ordinary, "20 MS/s synthetic SPI four modes: decoder bytes and native data use actual sampling edges");
        Check(discontinuous, "SPI/native four-mode seam: no stitched word or fabricated sample edge");
    }
}
