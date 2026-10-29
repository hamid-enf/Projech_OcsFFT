using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Power;

// Line protocol for the independent Python/Fraction oracle. No fixture is
// accepted as a metrology reference; these are generated synthetic currents.
internal static class ProfilerOracle
{
    private static string F(double x) { return x.ToString("R", CultureInfo.InvariantCulture); }
    internal static int Emit()
    {
        try
        {
            var bands = new[] { new PowerBand("negative", -2, -0.5), new PowerBand("low", 0, 0.4), new PowerBand("high", 0.5, 2) };
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                string[] fields = line.Split('|');
                if (fields.Length == 5 && fields[0] == "B")
                {
                    double sleep = double.Parse(fields[1], CultureInfo.InvariantCulture);
                    double events = double.Parse(fields[2], CultureInfo.InvariantCulture);
                    double charge = double.Parse(fields[3], CultureInfo.InvariantCulture);
                    double capacity = double.Parse(fields[4], CultureInfo.InvariantCulture);
                    double average = BatteryLife.AverageCurrent(sleep, events, charge);
                    Console.WriteLine("B|" + F(average) + "|" + F(BatteryLife.EstimateDays(capacity, average)));
                    continue;
                }
                if (fields.Length != 3) throw new ArgumentException("Expected fs|voltage|samples or B|sleep|events|charge|capacity.");
                double fs = double.Parse(fields[0], CultureInfo.InvariantCulture);
                double voltage = double.Parse(fields[1], CultureInfo.InvariantCulture);
                string[] items = fields[2].Split(',');
                var samples = new double[items.Length];
                for (int i = 0; i < items.Length; i++) samples[i] = double.Parse(items[i], CultureInfo.InvariantCulture);
                PowerProfile p = PowerProfiler.Analyze(samples, fs, bands, voltage);
                var states = new List<string>();
                foreach (PowerStateStats row in p.States)
                    states.Add(row.State + ":" + row.SampleCount + ":" + F(row.DurationSeconds) + ":" + F(row.MeanAmps)
                        + ":" + F(row.ChargeCoulombs) + ":" + row.SegmentCount);
                var segments = new List<string>();
                foreach (PowerSegment row in p.Segments)
                    segments.Add(row.State + ":" + row.StartIndex + ":" + row.EndIndexInclusive + ":"
                        + F(row.DurationSeconds) + ":" + F(row.MeanAmps) + ":" + F(row.ChargeCoulombs));
                Console.WriteLine(F(p.DurationSeconds) + "|" + F(p.MeanAmps) + "|" + F(p.TotalChargeCoulombs)
                    + "|" + F(p.EnergyJoules) + "|" + (p.HasEnergy ? "1" : "0") + "|" + p.UnclassifiedCount
                    + "|" + F(p.UnclassifiedChargeCoulombs) + "|" + string.Join(",", states.ToArray())
                    + "|" + string.Join(",", segments.ToArray()));
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Oracle emitter error: " + ex);
            return 1;
        }
    }
}
