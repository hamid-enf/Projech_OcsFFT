using System;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;
using System.Threading;

// Adapter for the independent Python oracle: one tab-separated request per
// line, bit-exact returned samples. Not part of the normal user's test.
internal static class ReaderOracle
{
    private static string Bits(double[] values)
    {
        string[] bits = new string[values.Length];
        for (int i = 0; i < values.Length; i++)
            bits[i] = unchecked((ulong)BitConverter.DoubleToInt64Bits(values[i])).ToString("X16", CultureInfo.InvariantCulture);
        return string.Join(",", bits);
    }
    private static string Indices(long[] values)
    {
        string[] text = new string[values.Length];
        for (int i = 0; i < values.Length; i++) text[i] = values[i].ToString(CultureInfo.InvariantCulture);
        return string.Join(",", text);
    }
    public static int Run()
    {
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            try
            {
                string[] fields = line.Split('\t');
                if (fields.Length != 4) throw new ArgumentException("Four fields required.");
                string path = fields[0];
                int budget = int.Parse(fields[1], CultureInfo.InvariantCulture);
                long start = long.Parse(fields[2], CultureInfo.InvariantCulture);
                long count = long.Parse(fields[3], CultureInfo.InvariantCulture);
                var header = CaptureFile.ReadHeader(path);
                double[] range = CaptureFile.LoadRangeChecked(path, start, count, header);
                int sparseStride, envStride; long[] indices; CaptureFile.CaptureHeaderInfo ownHeader;
                double[] sparse = CaptureFile.LoadDecimatedStridedChecked(path, budget, header, out sparseStride);
                double[] envelope = CaptureFile.LoadDecimatedChecked(path, budget, header, CancellationToken.None,
                    out envStride, out indices, out ownHeader);
                Console.WriteLine(string.Join("\t", new[] { sparseStride.ToString(CultureInfo.InvariantCulture),
                    envStride.ToString(CultureInfo.InvariantCulture), Bits(range), Bits(sparse), Bits(envelope),
                    Indices(indices), ownHeader.SampleCount.ToString(CultureInfo.InvariantCulture) }));
            }
            catch (Exception ex) { Console.WriteLine("ERROR\t" + ex.GetType().Name + "\t" + ex.Message.Replace('\t', ' ')); }
        }
        return 0;
    }
}
