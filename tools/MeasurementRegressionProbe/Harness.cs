// Product Measurement Suite methods are inserted verbatim by run_linux.py.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
internal static class MeasurementRegressionProbe
{
    // INSERT_PRODUCT_METHODS
    private static int passed, failed;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) passed++; else failed++; }
    public static int Main()
    {
        var cycle = new IeeeCycleRecord { Vpp = 1.25, Vmin = double.NaN, Vmax = double.NaN,
            PeriodSeconds = .004, FrequencyHz = 250, RisingSlewVoltsPerSec = 1e9, FallingSlewVoltsPerSec = 1e6 };
        Check("Vpp trend uses the supplied finite Vpp without multiplying unknown extrema by zero", ExtractCycleMetric(cycle, "vpp") == 1.25);
        Check("Vpp missing stays missing", double.IsNaN(ExtractCycleMetric(new IeeeCycleRecord { Vpp = double.NaN, Vmin = 0, Vmax = 1 }, "vpp")));
        Check("cycle period and frequency remain unchanged", ExtractCycleMetric(cycle, "period") == .004 && ExtractCycleMetric(cycle, "frequency") == 250);
        Check("positive ns/us/ms slew format", FormatSlewRate(1e9) == "1 V/ns" && FormatSlewRate(1e6) == "1 V/µs" && FormatSlewRate(1e3) == "1 V/ms");
        Check("negative ns/us/ms slew uses magnitude for unit and preserves sign", FormatSlewRate(-1e9) == "-1 V/ns" && FormatSlewRate(-1e6) == "-1 V/µs" && FormatSlewRate(-1e3) == "-1 V/ms");
        Check("small signed slew and unknowns remain honest", FormatSlewRate(-2.5) == "-2.5 V/s" && FormatSlewRate(double.NaN) == "—" && FormatSlewRate(double.PositiveInfinity) == "—");
        Console.WriteLine("MEASUREMENT APP METHOD PROBE: " + passed + " passed / " + failed + " failed (synthetic; no WPF or board)");
        return failed == 0 ? 0 : 1;
    }
}
