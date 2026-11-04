// R554: the display formatters — integer, culture-safe structure only (the
// decimal separator is the machine's, so these checks never pin it).
using System;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.Core
{
    internal static class StatsFormatTests
    {
        public static void Run()
        {
            SelfTest.Section("Display formatters (R554)");

            SelfTest.Check(Stats.Format.Bytes(0) == "0 B" && Stats.Format.Bytes(-5) == "0 B",
                "R554: zero and negative byte counts read as 0 B",
                "0 B, 0 B");

            SelfTest.Check(Stats.Format.Bytes(512) == "512 B",
                "R554: below 1 kB the count stays a whole number with a space",
                "512 B");

            SelfTest.Check(Stats.Format.Bytes(1024).EndsWith(" kB") && Stats.Format.Bytes(1024).StartsWith("1"),
                "R554: 1024 bytes become one kB, not 1024 B",
                Stats.Format.Bytes(1024));

            SelfTest.Check(Stats.Format.Bytes(1536).EndsWith(" kB") && Stats.Format.Bytes(1536).StartsWith("1"),
                "R554: 1536 bytes stay in the kB unit",
                Stats.Format.Bytes(1536));

            SelfTest.Check(Stats.Format.Bytes(1024L * 1024L).EndsWith(" MB"),
                "R554: a megabyte is a megabyte", Stats.Format.Bytes(1024L * 1024L));

            long tb = 1024L * 1024L * 1024L * 1024L;
            SelfTest.Check(Stats.Format.Bytes(tb).EndsWith(" TB") && Stats.Format.Bytes(tb).StartsWith("1"),
                "R554: the top unit is TB and it does not roll over",
                Stats.Format.Bytes(tb));

            SelfTest.Check(Stats.Format.Rate(1500.4).EndsWith(" kB/s"),
                "R554: a rate is the byte formatter plus /s", Stats.Format.Rate(1500.4));

            SelfTest.Check(Stats.Format.Rate(-10.0) == "0 B/s",
                "R554: a negative rate reads 0 B/s instead of a negative number",
                Stats.Format.Rate(-10.0));

            SelfTest.Check(Stats.Format.Points(2000000) == "2 M" && Stats.Format.Points(3000) == "3 k"
                    && Stats.Format.Points(1500) == "1500" && Stats.Format.Points(0) == "0",
                "R554: points keep their exact value unless a whole k or M divides them",
                "2 M, 3 k, 1500, 0");

            SelfTest.Check(Stats.Format.Points(1000000) == "1 M" && Stats.Format.Points(999999) == "999999",
                "R554: one million rounds up to M, one less does not",
                "1 M vs 999999");
        }
    }
}
