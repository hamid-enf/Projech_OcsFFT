using System;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;

// Line-oriented adapter around the production projection. The expected
// arrays and no-crossing invariants live in the separate Python program.
internal static class ProjectionOracle
{
    private static double Decode(string text)
    {
        ulong bits = ulong.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return BitConverter.Int64BitsToDouble(unchecked((long)bits));
    }
    private static string Encode(double value)
    {
        return unchecked((ulong)BitConverter.DoubleToInt64Bits(value)).ToString("X16", CultureInfo.InvariantCulture);
    }
    internal static int Run()
    {
        string line;
        try
        {
            while ((line = Console.ReadLine()) != null)
            {
                string[] fields = line.Split('|');
                if (fields.Length != 5) throw new ArgumentException("Expected five fields.");
                int budget = int.Parse(fields[0], CultureInfo.InvariantCulture);
                double rate = Decode(fields[1]), origin = Decode(fields[2]);
                string[] packed = fields[3] == "-" ? new string[0] : fields[3].Split(',');
                string[] cuts = fields[4] == "-" ? new string[0] : fields[4].Split(',');
                var values = new double[packed.Length];
                var seams = new int[cuts.Length];
                for (int i = 0; i < values.Length; i++) values[i] = Decode(packed[i]);
                for (int i = 0; i < seams.Length; i++) seams[i] = int.Parse(cuts[i], CultureInfo.InvariantCulture);
                CaptureTracePoints points = CaptureTraceProjection.Create(values, seams, rate, origin, budget);
                string[] xs = new string[points.X.Length], ys = new string[points.Y.Length];
                for (int i = 0; i < xs.Length; i++) { xs[i] = Encode(points.X[i]); ys[i] = Encode(points.Y[i]); }
                Console.WriteLine(points.HiddenBuckets.ToString(CultureInfo.InvariantCulture) + "|"
                    + points.EdgeBreakBuckets.ToString(CultureInfo.InvariantCulture) + "|"
                    + (xs.Length == 0 ? "-" : string.Join(",", xs)) + "|"
                    + (ys.Length == 0 ? "-" : string.Join(",", ys)));
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Projection oracle adapter failed: " + ex);
            return 1;
        }
    }
}
