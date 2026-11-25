// =====================================================================
// ENF OcsFFT — Core / Units / EngineeringFormat.cs
// ---------------------------------------------------------------------
// R198 (the chart epoch, wave 1): THE ENGINEERING UNIT FORMATTER —
// the one axis/readout number style for every chart in the app.
// The scan-round complaint was fundamental: axes carried no units,
// near-zero values printed a bare "0", and there was no standard
// prefix scale. This engine is the fix's arithmetic half (the
// Charting half is the EngineeringLabelProvider; the windows carry
// the axis TITLES with the units).
//
// TWO ENTRY POINTS (the twin is mirror_r198.py — 34/34 pins green
// before this file existed):
//   * Format(value, unit) — the READOUT style: the SI-scaled mantissa,
//     a space, then the prefix GLUED to the unit ("1.234 kHz",
//     "150 ns", "-2.5 mV"). Zero carries the unit ("0 V"). The
//     specials print bare: "NaN", "∞", "-∞".
//   * Tick(value, siPrefix) — the AXIS-TICK style: the SI-scaled
//     number with its prefix, NO unit (the axis title carries the
//     unit — instrument convention): "1 k", "100 µ", "24 M". The
//     plain mode (dB, deg, samples, unitless) prints "0.###" trimmed.
//
// DESIGN HONESTY:
//   * the prefix table is exactly p n µ m '' k M G T — twelve decades,
//     1e-12 .. <1e15. BEYOND it a non-zero value prints the exponent
//     form ("1e-13", "3e15") rather than inventing a prefix (no "f",
//     no "P" — the table is pinned, the fallback is honest);
//   * up to three decimals, trailing zeros trimmed — the C#
//     ToString("0.###") convention, byte-identical to the mirror's
//     %.3f + rstrip;
//   * the decade index carries a +1e-9 epsilon so exact powers of ten
//     land on their own decade despite log10 dust (0.001 logs as
//     -2.9999999999999996);
//   * a TOTAL function: no input throws (a label provider must never
//     take an axis down); null unit reads as "".
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Units
{
    /// <summary>The engineering-unit formatter for chart axes and
    /// readouts: SI prefixes by decade, honest beyond-table
    /// exponent fallback, trimmed decimals.</summary>
    public static class EngineeringFormat
    {
        // index = decade + 4: p n µ m '' k M G T
        private static readonly string[] Prefixes =
            { "p", "n", "\u00B5", "m", "", "k", "M", "G", "T" };

        /// <summary>Format a readout with its unit: the SI-scaled
        /// mantissa, a space, prefix + unit. Zero carries the unit;
        /// NaN/∞ print bare; beyond the table the exponent form with
        /// the unit ("3e15 Hz"). A null or empty unit reads
        /// unitless.</summary>
        public static string Format(double value, string unit)
        {
            string u = unit ?? "";
            if (double.IsNaN(value)) return "NaN";
            if (double.IsPositiveInfinity(value)) return "\u221E";
            if (double.IsNegativeInfinity(value)) return "-\u221E";
            if (value == 0.0) return u.Length == 0 ? "0" : "0 " + u;
            int k, e;
            double m;
            if (Decade(value, out k, out m, out e))
            {
                return Mantissa(m) + " " + Prefixes[k + 4] + u;
            }
            return Mantissa(m) + "e" + e.ToString(CultureInfo.InvariantCulture)
                + (u.Length == 0 ? "" : " " + u);
        }

        /// <summary>Format an axis tick. siPrefix = true scales by
        /// decade and appends the prefix (no unit — the axis title
        /// carries it); false prints the plain trimmed value (dB,
        /// degrees, samples). Zero prints "0"; beyond the prefix
        /// table the exponent form ("1e16", "2.5e-13").</summary>
        public static string Tick(double value, bool siPrefix)
        {
            if (double.IsNaN(value)) return "NaN";
            if (double.IsPositiveInfinity(value)) return "\u221E";
            if (double.IsNegativeInfinity(value)) return "-\u221E";
            if (value == 0.0) return "0";
            if (!siPrefix) return Mantissa(value);
            int k, e;
            double m;
            if (Decade(value, out k, out m, out e))
            {
                string prefix = Prefixes[k + 4];
                return Mantissa(m) + (prefix.Length == 0 ? "" : " " + prefix);
            }
            return Mantissa(m) + "e" + e.ToString(CultureInfo.InvariantCulture);
        }

        private static readonly string[] TimeUnitNames = { "s", "ms", "\u00B5s", "ns" };
        private static readonly double[] TimeUnitScales = { 1.0, 1e-3, 1e-6, 1e-9 };

        /// <summary>R124 (his axis verdict: no standard unit — at small
        /// scales the ticks all read ~0): the TIME tick. The unit follows
        /// the visible SPAN — "zoomed out: seconds; zoom in: milli;
        /// deeper: micro" — and the decimals derive from the span so
        /// neighbouring ticks ALWAYS differ, even deep-zoomed at a large
        /// absolute offset (the case the magnitude-driven SI Tick cannot
        /// express: there every tick rounds to the same "1.23"). A
        /// missing span (NaN / &lt;= 0 — the first frames before a chart
        /// feeds it) falls back to the value's own magnitude.</summary>
        public static string TimeTick(double valueSeconds, double spanSeconds)
        {
            if (double.IsNaN(valueSeconds)) return "NaN";
            if (double.IsPositiveInfinity(valueSeconds)) return "\u221E";
            if (double.IsNegativeInfinity(valueSeconds)) return "-\u221E";
            double span = spanSeconds;
            if (double.IsNaN(span) || span <= 0.0)
            {
                span = valueSeconds != 0.0 ? Math.Abs(valueSeconds) : 1.0;
            }
            int u = TimeUnitScales.Length - 1;
            for (int i = 0; i < TimeUnitScales.Length; i++)
            {
                if (span / TimeUnitScales[i] >= 1.0) { u = i; break; }
            }
            double scale = TimeUnitScales[u];
            double spanU = span / scale;
            // ~10 major ticks across the span; one guard digit beyond the
            // step's decade so 1/2/2.5/5 steps all print exactly.
            int decimals = (int)Math.Ceiling(Math.Log10(40.0 / spanU));
            if (decimals < 0) decimals = 0;
            if (decimals > 9) decimals = 9;
            double v = valueSeconds / scale;
            if (Math.Abs(v) < 0.5 * Math.Pow(10.0, -decimals)) v = 0.0;   // never "-0.0"
            return v.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture),
                              CultureInfo.InvariantCulture)
                   + " " + TimeUnitNames[u];
        }

        // value = m · 10^(3k) with |m| in [1, 1000) — or, beyond the
        // table, m · 10^e with |m| in [1, 10). Returns true when the
        // decade k is inside the prefix table.
        private static bool Decade(double value, out int k, out double m,
            out int e)
        {
            double abs = Math.Abs(value);
            k = (int)Math.Floor(Math.Log10(abs) / 3.0 + 1e-9);
            e = 0;
            if (k >= -4 && k <= 4)
            {
                m = value / Math.Pow(10.0, 3 * k);
                if (Math.Abs(m) >= 1000.0)
                {
                    // dust at the decade seam (999.9999999 → k+1)
                    k++;
                    m = value / Math.Pow(10.0, 3 * k);
                }
                return true;
            }
            e = (int)Math.Floor(Math.Log10(abs) + 1e-9);
            m = value / Math.Pow(10.0, e);
            return false;
        }

        // up to three decimals, trailing zeros trimmed, "-0" → "0"
        private static string Mantissa(double m)
        {
            string s = m.ToString("0.###", CultureInfo.InvariantCulture);
            return s == "-0" ? "0" : s;
        }
    }
}
