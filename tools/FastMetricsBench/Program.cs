// =====================================================================
// FastMetricsBench — M4 / D2 evidence tool (not wired into the drain).
// 1) correctness fuzz: FastWindowMetrics fed from the SIMD pyramid vs
//    the legacy RunningMeasurements state machine (same samples).
// 2) throughput: pyramid ingest MS/s and GB/s per format (AVX2 path).
// 3) QueryAlignedL0Span cost for a 10k-sample display window.
// 4) zero-crossing scalar sweep cost (ns per sample).
// Run: dotnet run --project tools/FastMetricsBench -c Release
// =====================================================================
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Signals;

internal static class Program
{
    private const int FuzzSamples = 1 << 16;          // 65,536 (multiple of 64)
    private const long BenchRetention = 1L << 24;     // 16 MSa/ch

    private static int Main()
    {
        Console.WriteLine("FastMetricsBench — pyramid-fed window metrics vs legacy per-sample measurement");
        Console.WriteLine("Runtime: " + RuntimeInformation.FrameworkDescription
            + "; AVX2: " + Avx2.IsSupported + "; SSE41: " + Sse41.IsSupported);
        if (!FuzzCheck(SampleCodeFormat.Int8)) return 1;
        if (!FuzzCheck(SampleCodeFormat.Int16)) return 1;
        Throughput(SampleCodeFormat.Int8);
        Throughput(SampleCodeFormat.Int16);
        QueryWindowCost();
        ZeroCrossThroughput();
        Console.WriteLine("FASTMETRICS BENCH DONE");
        return 0;
    }

    private static bool FuzzCheck(SampleCodeFormat format)
    {
        var rnd = new Random(987654);
        int n = FuzzSamples;
        double[] f64 = new double[n];
        int i;
        for (i = 0; i < n; i++)
        {
            double v = 90.0 * Math.Sin(i * 0.021) + (rnd.NextDouble() - 0.5) * 30.0;
            f64[i] = format == SampleCodeFormat.Int8 ? Math.Round(Math.Max(-120.0, Math.Min(120.0, v))) : Math.Round(Math.Max(-30000.0, Math.Min(30000.0, v)));
        }

        SimdEnvelopePyramid pyramid = new SimdEnvelopePyramid(format, BenchRetention);
        if (format == SampleCodeFormat.Int8)
        {
            sbyte[] page = new sbyte[n];
            for (i = 0; i < n; i++) page[i] = unchecked((sbyte)(long)f64[i]);
            pyramid.IngestAlignedInt8Blocks(0, page, 0, n / 64);
        }
        else
        {
            short[] page = new short[n];
            for (i = 0; i < n; i++) page[i] = unchecked((short)(long)f64[i]);
            pyramid.IngestAlignedInt16Blocks(0, page, 0, n / 64);
        }

        PyramidAggregate span = pyramid.QueryAlignedL0Span(0, n / 64);
        FastWindowMetrics metrics = new FastWindowMetrics();
        metrics.Add(span);

        RunningMeasurements legacy = new RunningMeasurements();
        legacy.Add(f64);

        bool ok = true;
        ok &= Check("MinRaw", metrics.MinRaw, legacy.Min, 1e-6, format);
        ok &= Check("MaxRaw", metrics.MaxRaw, legacy.Max, 1e-6, format);
        ok &= Check("VppRaw", metrics.VppRaw, legacy.Vpp, 1e-6, format);
        ok &= Check("MeanRaw", metrics.MeanRaw, legacy.Mean, 1e-6, format);
        ok &= Check("RmsRaw", metrics.RmsRaw, legacy.Rms, 1e-6, format);
        Console.WriteLine((ok ? "FUZZ PASS" : "FUZZ FAIL") + " [" + format + "] vpp pyramid="
            + metrics.VppRaw.ToString("R", CultureInfo.InvariantCulture)
            + " legacy=" + legacy.Vpp.ToString("R", CultureInfo.InvariantCulture)
            + " zeros=" + metrics.ZeroCrossings.ToString(CultureInfo.InvariantCulture));
        return ok;
    }

    private static bool Check(string name, double actual, double expected, double tol, SampleCodeFormat format)
    {
        double scale = Math.Max(1.0, Math.Abs(expected));
        bool pass = Math.Abs(actual - expected) <= (tol * scale);
        if (!pass)
        {
            Console.WriteLine("  MISMATCH " + name + " [" + format + "]: pyramid="
                + actual.ToString("R", CultureInfo.InvariantCulture)
                + " legacy=" + expected.ToString("R", CultureInfo.InvariantCulture));
        }
        return pass;
    }

    private static void Throughput(SampleCodeFormat format)
    {
        int blocks = 1 << 13;          // 8192 blocks = 512k samples per iteration
        int n = blocks * 64;
        sbyte[] page8 = null;
        short[] page16 = null;
        int k;
        if (format == SampleCodeFormat.Int8)
        {
            page8 = new sbyte[n];
            for (k = 0; k < n; k++) page8[k] = unchecked((sbyte)((k * 2654435761L) >> 13));
        }
        else
        {
            page16 = new short[n];
            for (k = 0; k < n; k++) page16[k] = unchecked((short)((k * 40503L) >> 7));
        }

        SimdEnvelopePyramid pyramid = new SimdEnvelopePyramid(format, BenchRetention);
        // warm-up: fill one 64k-page of buckets so tiers are hot
        if (format == SampleCodeFormat.Int8) pyramid.IngestAlignedInt8Blocks(0, page8, 0, blocks);
        else pyramid.IngestAlignedInt16Blocks(0, page16, 0, blocks);

        long g = blocks * 64L;
        long fed = 0;
        int bytesPerSample = format == SampleCodeFormat.Int8 ? 1 : 2;
        Stopwatch watch = Stopwatch.StartNew();
        do
        {
            if (format == SampleCodeFormat.Int8) pyramid.IngestAlignedInt8Blocks(g, page8, 0, blocks);
            else pyramid.IngestAlignedInt16Blocks(g, page16, 0, blocks);
            g += blocks * 64L;
            fed += n;
        } while (watch.Elapsed.TotalSeconds < 2.0);
        watch.Stop();
        double seconds = watch.Elapsed.TotalSeconds;
        double msPerSec = fed / seconds / 1.0e6;
        double gbPerSec = ((double)fed * bytesPerSample) / seconds / 1.0e9;
        Console.WriteLine("Ingest [" + format + "]: " + msPerSec.ToString("0.0", CultureInfo.InvariantCulture)
            + " MS/s; " + gbPerSec.ToString("0.00", CultureInfo.InvariantCulture)
            + " GB/s input; total " + fed.ToString(CultureInfo.InvariantCulture) + " samples in "
            + seconds.ToString("0.00", CultureInfo.InvariantCulture) + " s");
    }

    private static void QueryWindowCost()
    {
        // 10k-sample display window = 157 L0 buckets; cost of one query.
        SimdEnvelopePyramid pyramid = new SimdEnvelopePyramid(SampleCodeFormat.Int8, BenchRetention);
        sbyte[] page = new sbyte[FuzzSamples];
        for (int i = 0; i < FuzzSamples; i++) page[i] = unchecked((sbyte)(i * 37));
        pyramid.IngestAlignedInt8Blocks(0, page, 0, FuzzSamples / 64);
        long span = 10000 / 64;
        Stopwatch watch = Stopwatch.StartNew();
        const int calls = 10000;
        long counted = 0;
        for (int i = 0; i < calls; i++)
        {
            PyramidAggregate a = pyramid.QueryAlignedL0Span(0, span);
            if (a.HasValid) counted += a.ValidCount;
        }
        Console.Write("valid samples in window query: " + counted.ToString(CultureInfo.InvariantCulture) + " · ");
        watch.Stop();
        double usPerCall = watch.Elapsed.TotalMilliseconds * 1000.0 / calls;
        Console.WriteLine("QueryAlignedL0Span(10k window): " + usPerCall.ToString("0.00", CultureInfo.InvariantCulture)
            + " us/call x10000 (includes retained valid samples check)");
    }

    private static void ZeroCrossThroughput()
    {
        const int n = 1 << 20;             // 1 Mi samples
        short[] buf = new short[n];
        for (int i = 0; i < n; i++) buf[i] = ((i >> 7) & 1) == 0 ? (short)500 : (short)-500;
        Stopwatch watch = Stopwatch.StartNew();
        long total = 0;
        for (int rep = 0; rep < 16; rep++) total += FastWindowMetrics.CountZeroCrossingsInt16(buf);
        watch.Stop();
        double nsPerElement = watch.Elapsed.TotalMilliseconds * 1.0e6 / ((double)n * 16.0);
        Console.WriteLine("ZeroCross sweep: " + total.ToString(CultureInfo.InvariantCulture)
            + " crossings; " + nsPerElement.ToString("0.00", CultureInfo.InvariantCulture) + " ns/sample");
    }
}
