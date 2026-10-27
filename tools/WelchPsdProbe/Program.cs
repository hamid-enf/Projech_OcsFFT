// Deterministic cross-check vectors for compare_scipy.py.
using System;
using System.Globalization;
using System.IO;
using Enf.OcsFFT.Core.Fft;
using System.Threading;

internal static class Program
{
    private sealed class Case
    {
        public string Name;
        public WindowKind Window;
        public int Frame, Overlap, Start, End;
        public bool RemoveMean;
        public int[] Boundaries;
    }

    private static void Values(TextWriter writer, double[] values)
    {
        writer.Write('[');
        for (int i = 0; i < values.Length; i++)
        {
            if (i != 0) writer.Write(',');
            writer.Write(values[i].ToString("R", CultureInfo.InvariantCulture));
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
            Console.Error.WriteLine("Usage: WelchPsdProbe <new-output.jsonl>");
            return 2;
        }
        const double fs = 48000;
        var samples = new double[4096];
        ulong state = 0x123456789ABCDEF0UL;
        for (int i = 0; i < samples.Length; i++)
        {
            state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
            double noise = ((state >> 11) / 9007199254740992.0 - 0.5) * 0.12;
            samples[i] = 0.37 + Math.Sin(2 * Math.PI * 1234.5 * i / fs)
                + 0.41 * Math.Cos(2 * Math.PI * 6732.25 * i / fs) + noise;
        }
        var cases = new[]
        {
            new Case { Name = "hann-offset-gate", Window = WindowKind.Hann, Frame = 256, Overlap = 128, Start = 17, End = 3079, Boundaries = new int[0] },
            new Case { Name = "hamming-demean", Window = WindowKind.Hamming, Frame = 512, Overlap = 64, Start = 0, End = 4096, RemoveMean = true, Boundaries = new int[0] },
            new Case { Name = "rect-seams-75pct", Window = WindowKind.Rect, Frame = 64, Overlap = 48, Start = 500, End = 3500, Boundaries = new[] { 777, 1234, 2388 } },
            new Case { Name = "flattop-seams", Window = WindowKind.FlatTop, Frame = 1024, Overlap = 512, Start = 0, End = 4096, Boundaries = new[] { 1111, 2222 } },
            new Case { Name = "blackman-harris-demean", Window = WindowKind.BlackmanHarris, Frame = 256, Overlap = 0, Start = 31, End = 4000, RemoveMean = true, Boundaries = new[] { 778, 2601 } },
            new Case { Name = "blackman", Window = WindowKind.Blackman, Frame = 128, Overlap = 96, Start = 16, End = 4040, Boundaries = new int[0] },
            new Case { Name = "kaiser-symmetric", Window = WindowKind.Kaiser, Frame = 128, Overlap = 64, Start = 0, End = 2048, RemoveMean = true, Boundaries = new[] { 900 } },
            new Case { Name = "gaussian-symmetric", Window = WindowKind.Gaussian, Frame = 128, Overlap = 64, Start = 0, End = 2048, Boundaries = new[] { 1199 } },
            new Case { Name = "two-sample-nyquist", Window = WindowKind.Rect, Frame = 2, Overlap = 1, Start = 100, End = 200, Boundaries = new[] { 151 } }
        };
        // CreateNew prevents overwriting a user's existing capture or output.
        using (var stream = new FileStream(args[0], FileMode.CreateNew, FileAccess.Write))
        using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
        {
            writer.Write("{\"samples\":"); Values(writer, samples); writer.WriteLine("}");
            foreach (Case c in cases)
            {
                WelchPsdResult result = WelchPsd.Analyze(samples, fs, c.Frame, c.Overlap,
                    c.Window, null, c.Start, c.End, c.Boundaries, c.RemoveMean, CancellationToken.None);
                writer.Write("{\"name\":\"" + c.Name + "\",\"window\":\"" + c.Window + "\",\"fs\":48000");
                writer.Write(",\"frame\":" + c.Frame + ",\"overlap\":" + c.Overlap
                    + ",\"start\":" + c.Start + ",\"end\":" + c.End
                    + ",\"remove_mean\":" + (c.RemoveMean ? "true" : "false")
                    + ",\"averages\":" + result.Averages + ",\"runs_used\":" + result.RunsUsed
                    + ",\"runs_short\":" + result.RunsTooShort + ",\"unused\":" + result.UnusedSamples
                    + ",\"enbw\":" + result.EquivalentNoiseBandwidthHz.ToString("R", CultureInfo.InvariantCulture));
                writer.Write(",\"boundaries\":"); Ints(writer, c.Boundaries);
                writer.Write(",\"frequencies\":"); Values(writer, result.FrequenciesHz);
                writer.Write(",\"density\":"); Values(writer, result.Density);
                writer.WriteLine("}");
            }
        }
        Console.WriteLine("Wrote " + cases.Length + " deterministic PSD vectors to " + args[0]);
        return 0;
    }
}
