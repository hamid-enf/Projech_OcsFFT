using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedEngineeringNumberTests
    {
        public static void Run()
        {
            PlainNumbers();
            PrefixedNumbers();
            ExplicitUnits();
            DimensionalRefusals();
            MissingAndNonfinite();
            CultureIndependence();
            CaseSensitivity();
            Whitespace();
            RoundTrip();
        }

        private static void Accept(string text, string unit, double expected)
        {
            bool accepted = RetainedEngineeringNumber.TryParse(text, unit, out double value, out string error);
            SelfTestHost.Check(accepted, "engineering numeric entry accepted: " + text + " " + unit + " / " + error);
            SelfTestHost.Check(error.Length == 0, "accepted engineering number has no stale error: " + text);
            double scale = Math.Max(Math.Abs(expected), 1e-300);
            SelfTestHost.Check(Math.Abs(value - expected) <= scale * 1e-14,
                "engineering prefix has expected dimensional scale: " + text);
        }

        private static void Refuse(string text, string unit)
        {
            bool accepted = RetainedEngineeringNumber.TryParse(text, unit, out _, out string error);
            SelfTestHost.Check(!accepted, "ambiguous or invalid dimensional entry refused: " + text + " / " + unit);
            SelfTestHost.Check(!string.IsNullOrWhiteSpace(error), "refused entry explains a remedy: " + text);
        }

        private static void PlainNumbers()
        {
            Accept("0", "V", 0);
            Accept("1", "ohm", 1);
            Accept("-1", "A", -1);
            Accept("+1", "V", 1);
            Accept("4.7", "ohm", 4.7);
            Accept(".47", "F", .47);
            Accept("1e3", "Hz", 1000);
            Accept("1E-3", "H", .001);
            Accept("-2.5e-6", "A", -2.5e-6);
            Accept("+2.5E+6", "Hz", 2.5e6);
        }

        private static void PrefixedNumbers()
        {
            Accept("4.7k", "ohm", 4700);
            Accept("100n", "F", 1e-7);
            Accept("10u", "H", 1e-5);
            Accept("10µ", "H", 1e-5);
            Accept("10μ", "H", 1e-5);
            Accept("2.2p", "F", 2.2e-12);
            Accept("10m", "A", .01);
            Accept("1M", "ohm", 1e6);
            Accept("2G", "ohm", 2e9);
            Accept("-3m", "V", -.003);
            Accept(".5k", "Hz", 500);
            Accept("1e-3k", "ohm", 1);
        }

        private static void ExplicitUnits()
        {
            Accept("4.7kohm", "ohm", 4700);
            Accept("4.7kΩ", "ohm", 4700);
            Accept("4700Ω", "ohm", 4700);
            Accept("4700ohm", "ohm", 4700);
            Accept("100nF", "F", 1e-7);
            Accept("10uH", "H", 1e-5);
            Accept("2.5mA", "A", .0025);
            Accept("3.3V", "V", 3.3);
            Accept("20kHz", "Hz", 20000);
            Accept("25mV/s", "V/s", .025);
            Accept("100K", "K", 100);
            Accept("2mJ/K", "J/K", .002);
            Accept("0.5W/K", "W/K", .5);
        }

        private static void DimensionalRefusals()
        {
            Refuse("1V", "A");
            Refuse("1A", "V");
            Refuse("1F", "H");
            Refuse("1H", "F");
            Refuse("1ohm", "V");
            Refuse("1Ω", "A");
            Refuse("1Hz", "s");
            Refuse("1s", "Hz");
            Refuse("1V/s", "V");
            Refuse("1mA", "ohm");
            Refuse("4k7", "ohm");
            Refuse("100NF", "F");
            Refuse("2*3", "V");
            Refuse("2+3", "A");
            Refuse("sqrt(2)", "1");
            Refuse("1/2", "1");
            Refuse("50%", "1");
            Refuse("1,000", "ohm");
            Refuse("4,7k", "ohm");
        }

        private static void MissingAndNonfinite()
        {
            Refuse(null, "V");
            Refuse("", "V");
            Refuse(" ", "V");
            Refuse("V", "V");
            Refuse("ohm", "ohm");
            Refuse("Ω", "ohm");
            Refuse("NaN", "V");
            Refuse("Infinity", "A");
            Refuse("-Infinity", "A");
            Refuse("1e309", "V");
            Refuse("1e308G", "ohm");
            Refuse("1e308GV", "V");
            Refuse(new string('1', 121), "V");
            Refuse("1", null);
        }

        private static void CultureIndependence()
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
                Accept("4.7k", "ohm", 4700);
                Accept("1.25mA", "A", .00125);
                Refuse("4,7k", "ohm");
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Accept("1e-9", "F", 1e-9);
                Refuse("1 000", "ohm");
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                Refuse("1,000", "ohm");
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        private static void CaseSensitivity()
        {
            Accept("1m", "V", .001);
            Accept("1M", "V", 1e6);
            Accept("1mV", "V", .001);
            Accept("1MV", "V", 1e6);
            Refuse("1K", "ohm");
            Refuse("1g", "ohm");
            Refuse("1U", "F");
            Refuse("1f", "F");
            Refuse("1v", "V");
        }

        private static void Whitespace()
        {
            Accept("  4.7k  ", "ohm", 4700);
            Accept("4.7 k", "ohm", 4700);
            Accept("4.7 k ohm", "ohm", 4700);
            Accept("4.7 k Ω", "ohm", 4700);
            Accept(" 100 n F ", "F", 1e-7);
            Refuse("1 2V", "V");
            Refuse("1 e3", "Hz");
        }

        private static void RoundTrip()
        {
            double[] values =
            {
                0,
                1e-15,
                1e-12,
                -1e-9,
                .001,
                .1,
                1,
                Math.PI,
                4700,
                1e9,
                1e12,
                double.Epsilon,
                double.MaxValue
            };
            foreach (double expected in values)
            {
                string text = expected.ToString("G17", CultureInfo.InvariantCulture);
                bool accepted = RetainedEngineeringNumber.TryParse(text, "V", out double actual, out string error);
                SelfTestHost.Check(accepted && error == "", "invariant retained value round trips through editor parser");
                SelfTestHost.Check(actual == expected, "G17 parser round trip preserves the exact retained double");
            }
        }
    }
}
