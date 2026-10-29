using System;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

// Adapter for the independent Python byte-level oracle; not the normal card.
internal static class ReferenceOracle
{
    internal static int Run()
    {
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            try
            {
                string[] fields = line.Split('\t');
                if (fields.Length != 2) throw new ArgumentException("Two fields required.");
                long max = long.Parse(fields[1], CultureInfo.InvariantCulture);
                var header = CaptureFile.ReadHeader(fields[0]);
                CaptureData data = CaptureFile.LoadBoundedChecked(fields[0], max, header, CancellationToken.None);
                string[] samples = new string[data.Samples.Length];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = unchecked((ulong)BitConverter.DoubleToInt64Bits(data.Samples[i]))
                        .ToString("X16", CultureInfo.InvariantCulture);
                string rate = unchecked((ulong)BitConverter.DoubleToInt64Bits(data.SampleRateHz))
                    .ToString("X16", CultureInfo.InvariantCulture);
                Console.WriteLine("OK\t" + rate + "\t" + string.Join(",", samples));
            }
            catch (Exception ex) { Console.WriteLine("ERROR\t" + ex.GetType().Name); }
        }
        return 0;
    }
}
