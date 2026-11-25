// Numeric seam against real Core; supplied values and expected answers are
// generated independently by run_linux.py. No WPF, board, or calibration.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
internal static class Program
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private static double Number(string s) { return double.Parse(s, NumberStyles.Float, C); }
    public static int Main()
    {
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            string[] p = line.Split(',');
            if (p.Length != 6) return 2;
            double probe = Number(p[0]), scale = Number(p[1]), offset = Number(p[2]);
            bool invert = p[3] == "1"; double voltage = Number(p[4]), band = Number(p[5]);
            var channel = new ScopeChannel();
            channel.Configure(probe, ChannelCoupling.DC, false, invert, scale, offset);
            Console.WriteLine(channel.RawFromVolts(voltage).ToString("R", C) + ","
                + channel.TriggerLevelFromVolts(voltage).ToString("R", C) + ","
                + channel.RawDeltaFromVolts(band).ToString("R", C));
        }
        return 0;
    }
}
