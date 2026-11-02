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
