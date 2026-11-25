// Deterministic block-mean vectors for compare_scipy.py.
using System;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

internal static class Program
{
    private static string Num(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    private static void Doubles(TextWriter writer, double[] values)
    {
        writer.Write('[');
        for (int i = 0; i < values.Length; i++)
        {
            if (i != 0) writer.Write(',');
            writer.Write(Num(values[i]));
        }
        writer.Write(']');
    }
    private static void Ints(TextWriter writer, int[] values)
    {
        writer.Write('[');
        for (int i = 0; i < values.Length; i++)
        {
            if (i != 0) writer.Write(',');
            writer.Write(values[i].ToString(CultureInfo.InvariantCulture));
        }
        writer.Write(']');
    }

    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: EresProbe <new-output.jsonl> | --bench");
            return 2;
        }
        if (args[0] == "--bench") return Benchmark();
        const double fs = 48000.0;
        var samples = new double[4096];
        ulong state = 0x123456789ABCDEF0UL;
        for (int i = 0; i < samples.Length; i++)
        {
            state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
            double noise = ((state >> 11) / 9007199254740992.0 - 0.5) * 0.12;
            samples[i] = 0.37 + Math.Sin(2 * Math.PI * 1234.5 * i / fs)
                + 0.41 * Math.Cos(2 * Math.PI * 6732.25 * i / fs) + noise;
        }
        int[] factors = { 2, 4, 8, 16, 32, 64 };
        int[] none = new int[0];
        int[] seams = { 777, 1234, 2388, 2390, 4090 };
        using (var stream = new FileStream(args[0], FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
        {
            writer.Write("{\"samples\":"); Doubles(writer, samples); writer.WriteLine("}");
            foreach (int factor in factors)
            {
                foreach (int[] boundaries in new[] { none, seams })
                {
                    EresResult result = EresFilter.Apply(samples, fs, factor, boundaries, CancellationToken.None);
                    writer.Write("{\"name\":\"k" + factor + (boundaries.Length == 0 ? "-continuous" : "-seams") + "\"");
                    writer.Write(",\"fs\":" + Num(fs) + ",\"factor\":" + factor
                        + ",\"output_fs\":" + Num(result.OutputSampleRateHz)
                        + ",\"delay\":" + Num(result.GroupDelayInputSamples)
                        + ",\"ideal_bits\":" + Num(result.IdealNoiseBits)
                        + ",\"nyquist_gain\":" + Num(result.OutputNyquistMagnitude)
                        + ",\"input_runs\":" + result.InputRuns
                        + ",\"short_runs\":" + result.RunsTooShort
                        + ",\"discarded\":" + result.DiscardedTailSamples);
                    writer.Write(",\"boundaries\":"); Ints(writer, boundaries);
                    writer.Write(",\"values\":"); Doubles(writer, result.Values);
                    writer.Write(",\"runs\":[");
                    for (int i = 0; i < result.Runs.Length; i++)
                    {
                        if (i != 0) writer.Write(',');
                        EresRun r = result.Runs[i];
                        writer.Write("[" + r.SourceRun + "," + r.InputStart + "," + r.InputEndExclusive
                            + "," + r.OutputStart + "," + r.OutputCount + "," + r.DiscardedTailSamples + "]");
                    }
                    writer.WriteLine("]}");
                }
            }
        }
        Console.WriteLine("Wrote 12 deterministic ERES vectors to " + args[0]);
        return 0;
    }

    // Scalar Core-only smoke benchmark. Output payload bytes are exact,
    // not a measurement of total allocations. This does not measure WPF,
    // disk, live capture or a board.
    private static int Benchmark()
    {
        const int count = 1 << 20, repeats = 25;
        var input = new double[count];
        for (int i = 0; i < input.Length; i++) input[i] = Math.Sin(i * 0.031);
        double checksum = 0;
        Console.WriteLine("ERES scalar Core-only benchmark: 1,048,576 samples, 3 warmups, 25 measured calls");
        foreach (int factor in new[] { 2, 4, 8, 16, 32, 64 })
        {
            for (int i = 0; i < 3; i++)
                checksum += EresFilter.Apply(input, 1000000, factor, null, CancellationToken.None).Values[0];
            var elapsed = new double[repeats];
            int outputCount = 0;
            for (int i = 0; i < repeats; i++)
            {
                var clock = Stopwatch.StartNew();
                EresResult result = EresFilter.Apply(input, 1000000, factor, null, CancellationToken.None);
                clock.Stop();
                elapsed[i] = clock.Elapsed.TotalMilliseconds;
                outputCount = result.Values.Length;
                checksum += result.Values[outputCount - 1];
            }
            Array.Sort(elapsed);
            Console.WriteLine("K={0}: median={1:F3} ms max={2:F3} ms output-value-payload={3} B",
                factor, elapsed[repeats / 2], elapsed[repeats - 1], (long)outputCount * sizeof(double));
        }
        Console.WriteLine("checksum=" + Num(checksum));
        return 0;
    }
}
