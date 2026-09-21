// =====================================================================
// ENF OcsFFT — Core / Fft / HarmonicLimits.cs
// ---------------------------------------------------------------------------
// R119 (Epoch 3.1): standard limit LINES with pass/fail verdicts — the
// D5 delta (the Tek IMDA pattern: every harmonic gets its limit bar and
// its pass/fail colour). Two engines:
//
//   * HarmonicLimitTable — per-order amplitude limits. The v1 built-in
//     "IEC 61000-3-2 Class A (H3..H13)" pins the six well-known odd
//     harmonic limits (2.30/1.14/0.77/0.40/0.33/0.21 A). HONEST SCOPING:
//     the 15..39 orders, classes B/C/D and the per-kW normalisation are
//     NOT in v1 — they land with the power pack (E3.6). Custom tables
//     cover everything else meanwhile;
//   * EvaluateThd — the IEEE-519 style total limit (voltage THD <= 5%
//     for systems below 69 kV; the class/table variants land with E3.6).
//
// Verdict semantics: an order in the table that was NOT measured (absent
// or NaN) is NotMeasured — reported, never silently passed, never a
// failure (the measurement scope is the user's choice); a measured value
// exactly ON the limit PASSES (inclusive).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Pass / Fail / not measured (NaN or absent — honest, never a
    /// silent pass and never a failure).</summary>
    public enum LimitStatus
    {
        Pass,
        Fail,
        NotMeasured
    }

    /// <summary>One order's verdict.</summary>
    public sealed class HarmonicVerdict
    {
        public readonly int Order;
        public readonly double Limit;
        public readonly double Measured;
        public readonly LimitStatus Status;

        public HarmonicVerdict(int order, double limit, double measured, LimitStatus status)
        {
            Order = order;
            Limit = limit;
            Measured = measured;
            Status = status;
        }
    }

    /// <summary>The overall gate outcome.</summary>
    public sealed class HarmonicGateResult
    {
        /// <summary>One verdict per table order, ascending.</summary>
        public List<HarmonicVerdict> Verdicts = new List<HarmonicVerdict>();
        /// <summary>True when no measured order exceeded its limit.</summary>
        public bool Passed;
        public int FailingCount;
        /// <summary>The lowest failing order, or null.</summary>
        public int? FirstFailingOrder;
    }

    public sealed class HarmonicLimitTable
    {
        /// <summary>Table name (shown on the chart / report).</summary>
        public readonly string Name;
        private readonly SortedDictionary<int, double> _limits;

        /// <summary>Build a named table (orders >= 1, limits > 0, finite).</summary>
        public HarmonicLimitTable(string name, IDictionary<int, double> limits)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Limit table needs a name.");
            }
            if (limits == null || limits.Count == 0)
            {
                throw new ArgumentException("Limit table needs at least one order.");
            }
            _limits = new SortedDictionary<int, double>();
            foreach (KeyValuePair<int, double> entry in limits)
            {
                if (entry.Key < 1)
                {
                    throw new ArgumentException("Harmonic order must be >= 1, got "
                        + entry.Key.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
                }
                if (!(entry.Value > 0) || double.IsInfinity(entry.Value))
                {
                    throw new ArgumentException("Limit for H" + entry.Key + " must be > 0.");
                }
                _limits[entry.Key] = entry.Value;
            }
            Name = name;
        }

        public int OrderCount
        {
            get { return _limits.Count; }
        }

        /// <summary>The table's (order, limit) pairs, ascending.</summary>
        public IEnumerable<KeyValuePair<int, double>> LimitsOfAll()
        {
            return _limits;
        }

        /// <summary>The limit of one order, or null when the table does not
        /// carry it.</summary>
        public double? LimitOf(int order)
        {
            double value;
            return _limits.TryGetValue(order, out value) ? value : (double?)null;
        }

        /// <summary>The FULL IEC 61000-3-2 Class A table, H2..H40 in
        /// amperes (the classic 230 V EN values, verified against the
        /// EPSMA/emcfastpass guides): odd H3..H13 pinned (2.30/1.14/0.77/
        /// 0.40/0.33/0.21), odd H15..H39 = 2.25/n, even H2/H4/H6 =
        /// 1.08/0.43/0.30, even H8..H40 = 1.84/n (that is 0.23 x 8/n).
        /// NOTE the honest scope: this evaluates the steady-state block —
        /// the formal IEC 61000-4-7 measurement apparatus (200 ms windows,
        /// 1.5 s smoothing) is NOT emulated; Classes C/D are power/PF
        /// dependent and land with the power-pack window, as does the
        /// (230/Vnom) scaling of the newer editions.</summary>
        /// <param name="vNomVolts">The network nominal phase voltage the
        /// (230/Vnom) scaling of the newer editions is applied for
        /// (default 230 -> factor 1.0, the classic EN table).</param>
        public static HarmonicLimitTable Iec61000_3_2_ClassA(double vNomVolts)
        {
            if (!(vNomVolts > 0) || double.IsInfinity(vNomVolts))
            {
                throw new ArgumentOutOfRangeException("vNomVolts",
                    "The nominal voltage must be > 0.");
            }
            double scale = 230.0 / vNomVolts;
            var limits = new Dictionary<int, double>();
            limits[2] = 1.08;
            limits[4] = 0.43;
            limits[6] = 0.30;
            for (int h = 8; h <= 40; h += 2) limits[h] = 1.84 / h;
            limits[3] = 2.30;
            limits[5] = 1.14;
            limits[7] = 0.77;
            limits[9] = 0.40;
            limits[11] = 0.33;
            limits[13] = 0.21;
            for (int h = 15; h <= 39; h += 2) limits[h] = 2.25 / h;
            if (Math.Abs(scale - 1.0) > 1e-12)
            {
                int[] keys = new int[limits.Count];
                limits.Keys.CopyTo(keys, 0);
                foreach (int h in keys) limits[h] *= scale;
            }
            string name = "IEC 61000-3-2 Class A (H2-H40)";
            if (Math.Abs(scale - 1.0) > 1e-12)
            {
                name += " @ " + vNomVolts.ToString("0.#",
                    System.Globalization.CultureInfo.InvariantCulture) + " V";
            }
            return new HarmonicLimitTable(name, limits);
        }

        /// <summary>Class B (portable tools): the Class A limits x 1.5
        /// (IEC 61000-3-2 Table 1 note).</summary>
        public static HarmonicLimitTable Iec61000_3_2_ClassB(double vNomVolts)
        {
            HarmonicLimitTable classA = Iec61000_3_2_ClassA(vNomVolts);
            var limits = new Dictionary<int, double>();
            foreach (KeyValuePair<int, double> entry in classA.LimitsOfAll())
            {
                limits[entry.Key] = 1.5 * entry.Value;
            }
            return new HarmonicLimitTable("IEC 61000-3-2 Class B (Class A x 1.5)", limits);
        }
    }

    public static class HarmonicGate
    {
        /// <summary>Evaluate measured harmonic amplitudes against a table.
        /// Orders the table carries but the measurement does not (or NaN
        /// measurements) are NotMeasured.</summary>
        public static HarmonicGateResult Evaluate(HarmonicLimitTable table,
            IDictionary<int, double> measured)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (measured == null) throw new ArgumentNullException("measured");
            var result = new HarmonicGateResult();
            foreach (KeyValuePair<int, double> entry in table.LimitsOfAll())
            {
                double limit = entry.Value;
                double value;
                if (!measured.TryGetValue(entry.Key, out value) || double.IsNaN(value))
                {
                    result.Verdicts.Add(new HarmonicVerdict(entry.Key, limit, double.NaN,
                        LimitStatus.NotMeasured));
                    continue;
                }
                bool pass = value <= limit;   // inclusive: ON the limit passes
                result.Verdicts.Add(new HarmonicVerdict(entry.Key, limit, value,
                    pass ? LimitStatus.Pass : LimitStatus.Fail));
                if (!pass)
                {
                    result.FailingCount++;
                    if (!result.FirstFailingOrder.HasValue) result.FirstFailingOrder = entry.Key;
                }
            }
            result.Passed = result.FailingCount == 0;
            return result;
        }

        /// <summary>The IEEE-519 style total gate: THD at the limit passes.</summary>
        public static LimitStatus EvaluateThd(double limitPercent, double thdPercent)
        {
            if (!(limitPercent > 0) || double.IsInfinity(limitPercent))
            {
                throw new ArgumentOutOfRangeException("limitPercent", "The THD limit must be > 0.");
            }
            if (double.IsNaN(thdPercent)) return LimitStatus.NotMeasured;
            return thdPercent <= limitPercent ? LimitStatus.Pass : LimitStatus.Fail;
        }
    }
}
