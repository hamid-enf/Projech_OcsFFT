using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>The R207 mask run-until campaign: the R197 one-shot
    /// spectrum-mask verdict becomes a CAMPAIGN — the run-until policy
    /// (the R206 engine, DELEGATED, not copied) over mask verdicts,
    /// plus the production diagnostic: the RECURRING FIRST-FAIL
    /// FREQUENCY (where does it break first, again and again — ties
    /// resolve to the lowest frequency) and the WORST RUN (the most
    /// failing bins; the earliest run on a tie). The engine is still
    /// PURE POLICY — it judges one verdict per acquisition, it never
    /// owns one. Input consistency is refused loudly; a verdict after
    /// the stop is refused with the R206 message.</summary>
    public sealed class MaskRunCampaign
    {
        private readonly RunUntilCampaign _inner;
        private readonly Dictionary<double, int> _firstFailCounts =
            new Dictionary<double, int>();
        private int _totalFails;
        private int _worstRunIndex;
        private int _worstRunFails;

        public MaskRunCampaign(RunUntilConfig config)
        {
            if (config == null)
            {
                throw new ArgumentException(
                    "The campaign configuration must not be null.");
            }
            _inner = new RunUntilCampaign(config);
        }

        /// <summary>The wrapped policy campaign (the R206 engine).</summary>
        public RunUntilCampaign Policy
        {
            get { return _inner; }
        }

        /// <summary>The total failing runs.</summary>
        public int TotalFails
        {
            get { return _totalFails; }
        }

        /// <summary>The run index (1-based) with the most failing
        /// bins; 0 when no run has failed yet.</summary>
        public int WorstRunIndex
        {
            get { return _worstRunIndex; }
        }

        /// <summary>The failing-bin count of the worst run.</summary>
        public int WorstRunFails
        {
            get { return _worstRunFails; }
        }

        /// <summary>The most recurring first-fail frequency, Hz (NaN
        /// when no run has failed; ties resolve to the lowest
        /// frequency).</summary>
        public double RecurringFailHz
        {
            get
            {
                if (_firstFailCounts.Count == 0)
                {
                    return double.NaN;
                }
                double bestHz = double.NaN;
                int bestCount = 0;
                foreach (KeyValuePair<double, int> pair in _firstFailCounts)
                {
                    if (pair.Value > bestCount
                        || (pair.Value == bestCount
                            && pair.Key < bestHz))
                    {
                        bestHz = pair.Key;
                        bestCount = pair.Value;
                    }
                }
                return bestHz;
            }
        }

        /// <summary>The recurrence count of the recurring first-fail
        /// frequency.</summary>
        public int RecurringFailCount
        {
            get
            {
                int best = 0;
                foreach (int count in _firstFailCounts.Values)
                {
                    if (count > best)
                    {
                        best = count;
                    }
                }
                return best;
            }
        }

        /// <summary>Record one acquisition's mask verdict. Returns
        /// true when the campaign STOPPED on this verdict (the goal
        /// met, or the budget reached — the R206 policy).</summary>
        public bool Record(bool passed, double firstFailHz,
            int failCount)
        {
            if (passed && !double.IsNaN(firstFailHz))
            {
                throw new ArgumentException(
                    "A passing run carries no first-fail frequency.");
            }
            if (!passed && double.IsNaN(firstFailHz))
            {
                throw new ArgumentException(
                    "A failing run needs its first-fail frequency.");
            }
            if (failCount < 0)
            {
                throw new ArgumentException(
                    "The fail-bin count must not be negative.");
            }
            if (!passed && failCount == 0)
            {
                throw new ArgumentException(
                    "A failing run needs at least one failing bin.");
            }
            bool stopped = _inner.Record(passed);
            if (!passed)
            {
                _totalFails++;
                int count;
                _firstFailCounts.TryGetValue(firstFailHz, out count);
                _firstFailCounts[firstFailHz] = count + 1;
                if (failCount > _worstRunFails)
                {
                    _worstRunFails = failCount;
                    _worstRunIndex = _inner.RunsTotal;
                }
            }
            return stopped;
        }

        /// <summary>The one-line campaign state: the policy line, the
        /// worst run, and the recurring first-fail (the diagnostics
        /// stay silent while no run has failed).</summary>
        public string StatusLine()
        {
            string line = _inner.StatusLine();
            if (_worstRunIndex > 0)
            {
                line += " \u00b7 worst run "
                    + _worstRunIndex.ToString(CultureInfo.InvariantCulture)
                    + " (" + _worstRunFails.ToString(
                        CultureInfo.InvariantCulture) + " bins)";
            }
            if (_firstFailCounts.Count > 0)
            {
                line += " \u00b7 first-fail recurs @ "
                    + RecurringFailHz.ToString("0.###",
                        CultureInfo.InvariantCulture)
                    + " Hz (" + RecurringFailCount.ToString(
                        CultureInfo.InvariantCulture)
                    + " of " + _totalFails.ToString(
                        CultureInfo.InvariantCulture) + " fails)";
            }
            return line;
        }
    }
}
