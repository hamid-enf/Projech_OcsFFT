using System;
using System.Globalization;
using Enf.OcsFFT.Core.Power;

// Line protocol for an independent rational oracle; input/output is synthetic.
internal static class SwitchingOracle
{
    private static string F(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    private static double Number(string value) { return double.Parse(value, CultureInfo.InvariantCulture); }
    private static string Event(SwitchingWindowResult value)
    {
        return F(value.DurationSeconds) + "," + F(value.SignedEnergyJoules) + ","
            + F(value.MinimumSampledPowerWatts) + "," + F(value.MaximumSampledPowerWatts) + ","
            + (value.HasNegativeSampledPower ? "1" : "0");
    }
    internal static int Emit()
    {
        try
        {
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                string[] fields = line.Split('|');
                if (fields.Length != 8) throw new ArgumentException("Expected fs|Hz-or--|onFirst|onLast|offFirst|offLast|volts|amps.");
                string[] vtext = fields[6].Split(','), itext = fields[7].Split(',');
                if (vtext.Length != itext.Length) throw new ArgumentException("Unequal array lengths.");
                var volts = new double[vtext.Length]; var amps = new double[itext.Length];
                for (int i = 0; i < volts.Length; i++) { volts[i] = Number(vtext[i]); amps[i] = Number(itext[i]); }
                var on = new SwitchingSampleWindow(int.Parse(fields[2], CultureInfo.InvariantCulture), int.Parse(fields[3], CultureInfo.InvariantCulture));
                var off = new SwitchingSampleWindow(int.Parse(fields[4], CultureInfo.InvariantCulture), int.Parse(fields[5], CultureInfo.InvariantCulture));
                double? frequency = fields[1] == "-" ? (double?)null : Number(fields[1]);
                SwitchingPairResult result = SwitchingPowerAnalysis.Analyze(volts, amps, Number(fields[0]), on, off, frequency);
                Console.WriteLine(Event(result.OnWindow) + "|" + Event(result.OffWindow) + "|"
                    + F(result.SumSignedEnergyJoules) + "|"
                    + (result.EstimatedRepeatedPowerWatts.HasValue ? F(result.EstimatedRepeatedPowerWatts.Value) : "-"));
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Switching oracle emitter error: " + ex);
            return 1;
        }
    }
}
