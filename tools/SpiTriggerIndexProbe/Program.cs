using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string name, string detail = "")
    { Console.WriteLine("[{0}] {1} {2}", ok ? "PASS" : "FAIL", name, detail); if (ok) passed++; else failed++; }
    private static void Emit(List<uint> w, int clk, int data, int cs, int count)
    { uint word = (uint)(clk | data << 1 | cs << 2); for (int i = 0; i < count; i++) w.Add(word); }
    private static LogicCapture Spi(bool initialCsActive, out int firstSample)
    {
        var words = new List<uint>();
        Emit(words, 0, 0, initialCsActive ? 0 : 1, 10);
        if (!initialCsActive) Emit(words, 0, 0, 0, 5); else Emit(words, 0, 0, 0, 5);
        firstSample = -1;
        foreach (byte value in new byte[] { 0xA5, 0x5A })
        for (int bit = 7; bit >= 0; bit--)
        {
            int data = (value >> bit) & 1;
            Emit(words, 0, data, 0, 6);
            if (firstSample < 0) firstSample = words.Count;
            Emit(words, 1, data, 0, 6); Emit(words, 0, data, 0, 6);
        }
        Emit(words, 0, 0, 1, 6);
        return new LogicCapture(words.ToArray(), 80000000, 3);
    }
    private static DecoderConfig Config()
    { var c = new DecoderConfig(); c.MapPin("sclk", 0); c.MapPin("mosi", 1); c.MapPin("cs", 2); return c; }
    private sealed class SampleGridDecoder : IDecoder
    {
        public string Name { get { return "grid"; } }
        public string Description { get { return "sample-grid synthetic decoder"; } }
        public DecoderPin[] Pins { get { return new DecoderPin[0]; } }
        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            var r = new DecoderResult();
            for (int i = 0; i < capture.SampleCount; i++)
                r.Rows.Add(new DecoderRow(i / capture.SampleRateHz, i / capture.SampleRateHz, "grid", "0x55", 0));
            return r;
        }
    }
    private sealed class RowsDecoder : IDecoder
    {
        private readonly DecoderResult _result;
        public RowsDecoder(DecoderResult result) { _result = result; }
        public string Name { get { return "custom rows"; } }
        public string Description { get { return "synthetic malformed and off-grid rows"; } }
        public DecoderPin[] Pins { get { return new DecoderPin[0]; } }
        public DecoderResult Decode(LogicCapture capture, DecoderConfig config) { return _result; }
    }
    private static void MainCases()
    {
        int sample; LogicCapture capture = Spi(false, out sample); var decoder = new SpiDecoder();
        ProtocolHit first = ProtocolTrigger.First(capture, decoder, Config(), "0xA5");
        List<ProtocolHit> all = ProtocolTrigger.All(capture, decoder, Config(), "0xA5");
        Check(sample == 21 && first.Found && first.Sample == sample, "real SPI first hit restores observed edge index",
            "observed=" + sample + " got=" + first.Sample);
        Check(all.Count == 1 && all[0].Sample == sample, "real SPI all hits restore observed edge index",
            "got=" + (all.Count == 0 ? -1 : all[0].Sample));
        Check(first.Text.Contains("0xA5") && !first.Text.Contains(SpiDecoder.UncertaintyPrefix), "clean SPI row remains navigable");
        LogicCapture unknown = Spi(true, out sample);
        ProtocolHit uncertain = ProtocolTrigger.First(unknown, decoder, Config(), "0xA5");
        Check(uncertain.Found && uncertain.Text.Contains(SpiDecoder.AlignmentUncertaintyTag)
            && !ProtocolMatcher.ParseLabelByte(uncertain.Text).HasValue,
            "post-capture navigation exposes uncertainty; byte matcher refuses that row");
        int bad = 0, cases = 0; string example = "";
        foreach (double rate in new[] { 80000000.0, 100000000.0, 12500000.0, 1000003.0, 123456789.0, 500000000.0 })
        {
            var grid = new LogicCapture(new uint[15000], rate, 1);
            var hits = ProtocolTrigger.All(grid, new SampleGridDecoder(), new DecoderConfig(), "55");
            if (hits.Count != grid.SampleCount) throw new Exception("missing rows");
            for (int i = 0; i < hits.Count; i++)
            {
                cases++;
                if (hits[i].Sample != i) { bad++; if (example.Length == 0) example = "rate=" + rate + " expected=" + i + " got=" + hits[i].Sample; }
            }
        }
        Check(bad == 0, "all grid timestamps round-trip to their observed integer indices", "cases=" + cases + " wrong=" + bad + " " + example);

        var badRows = new DecoderResult(); badRows.Rows.Add(null);
        badRows.Rows.Add(new DecoderRow(double.NaN, 0, "bad", "target", 0));
        badRows.Rows.Add(new DecoderRow(double.PositiveInfinity, 0, "bad", "target", 0));
        badRows.Rows.Add(new DecoderRow(double.NegativeInfinity, 0, "bad", "target", 0));
        badRows.Rows.Add(new DecoderRow(21.0 / capture.SampleRateHz, 0, "good", "target", 1));
        badRows.Rows.Add(new DecoderRow(22.0 / capture.SampleRateHz, 0, "good", "target", 1));
        ProtocolHit cleanFirst = ProtocolTrigger.First(capture, new RowsDecoder(badRows), null, "target");
        var cleanAll = ProtocolTrigger.All(capture, new RowsDecoder(badRows), null, "target");
        Check(cleanFirst.Found && cleanFirst.Sample == 21 && cleanFirst.Total == 2,
            "First skips null and non-finite rows without inflating totals");
        Check(cleanAll.Count == 2 && cleanAll[0].Sample == 21 && cleanAll[1].Sample == 22
            && cleanAll[0].Total == 2 && cleanAll[1].Total == 2,
            "All skips null and non-finite rows, preserves order and totals");
        var onlyBad = new DecoderResult(); onlyBad.Rows.Add(null); onlyBad.Rows.Add(new DecoderRow(double.NaN, 0, "bad", "target"));
        Check(!ProtocolTrigger.First(capture,new RowsDecoder(onlyBad),null,"").Found
            && ProtocolTrigger.All(capture,new RowsDecoder(onlyBad),null,"").Count == 0,
            "no valid row remains an honest miss");
        var offGrid = new DecoderResult();
        foreach(double t in new[] { -1.0, 0.0, 0.5/capture.SampleRateHz, 1.499/capture.SampleRateHz,
            1.5/capture.SampleRateHz, double.MaxValue })
            offGrid.Rows.Add(new DecoderRow(t, 0, "off-grid", "target"));
        var arbitrary = ProtocolTrigger.All(capture,new RowsDecoder(offGrid),null,"target");
        int[] expectedIndices = { 0, 0, 1, 1, 2, int.MaxValue };
        bool bounded = arbitrary.Count == expectedIndices.Length;
        for(int i=0;i<arbitrary.Count && i<expectedIndices.Length;i++)
            bounded &= arbitrary[i].Sample == expectedIndices[i] && arbitrary[i].Seconds == offGrid.Rows[i].StartSeconds;
        Check(bounded, "off-grid nearest and ties plus legacy bounds leave seconds unchanged");
        var errorResult = new DecoderResult { Error = "fake decode error" };
        errorResult.Rows.Add(new DecoderRow(0,0,"kind","target"));
        Check(!ProtocolTrigger.First(capture,new RowsDecoder(errorResult),null,"target").Found
            && ProtocolTrigger.All(capture,new RowsDecoder(errorResult),null,"target").Count == 0,
            "decoder error cannot become a trigger hit");
    }
    private static int Main()
    {
        try { MainCases(); } catch (Exception e) { failed++; Console.WriteLine("[ERROR] " + e); }
        Console.WriteLine("RESULT: {0} passed / {1} failed", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
