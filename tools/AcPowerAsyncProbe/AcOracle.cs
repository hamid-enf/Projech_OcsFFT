using System;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Power;

// Synthetic line protocol for the independent Python rational time-domain
// oracle. It is not a calibration, harmonic-reference or hardware test.
internal static class AcOracle
{
    private static double Number(string text) { return double.Parse(text, CultureInfo.InvariantCulture); }
    private static string Format(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }

    internal static int Emit()
    {
        try
        {
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                string[] fields = line.Split('|');
                if (fields.Length != 4) throw new ArgumentException("Expected fs|shunt-or--|volts|current-or-shunt-volts.");
                string[] vs = fields[2].Split(','), signal = fields[3].Split(',');
                if (vs.Length != signal.Length) throw new ArgumentException("Unequal sample counts.");
                var voltage = new double[vs.Length]; var current = new double[signal.Length];
                for (int n = 0; n < voltage.Length; n++) { voltage[n] = Number(vs[n]); current[n] = Number(signal[n]); }
                double rate = Number(fields[0]);
                string shunt = fields[1] == "-" ? "" : fields[1];
                var v = PowerGuardChecks.Capture(voltage, rate); var i = PowerGuardChecks.Capture(current, rate);
                PowerMetrics m = PowerCaptureGuard.AnalyzeAssumingAligned(v, i, shunt, true, 20, CancellationToken.None);
                Console.WriteLine(Format(m.Vrms) + "|" + Format(m.Irms) + "|" + Format(m.ActiveW)
                    + "|" + Format(m.ApparentVa) + "|" + Format(m.PowerFactor));
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("AC oracle emitter error: " + ex);
            return 1;
        }
    }
}
