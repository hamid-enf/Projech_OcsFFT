using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Power
{
    public sealed class PowerProfileStreamCompareRow
    {
        public readonly string State;
        public readonly double BaselineMeanAmps;
        public readonly double CandidateMeanAmps;
        public readonly bool IsComparable;
        public readonly double DeltaPercent;
        public readonly bool Pass;

        internal PowerProfileStreamCompareRow(string state, double baselineMeanAmps,
            double candidateMeanAmps, bool isComparable, double deltaPercent, bool pass)
        {
            State = state;
            BaselineMeanAmps = baselineMeanAmps;
            CandidateMeanAmps = candidateMeanAmps;
            IsComparable = isComparable;
            DeltaPercent = deltaPercent;
            Pass = pass;
        }
    }

    public sealed class PowerProfileStreamCompareResult
    {
        private readonly PowerProfileStreamCompareRow[] _rows;
        public readonly bool BandDefinitionsMatch;
        public readonly bool HasUnclassifiedSamples;
        public readonly bool ComparisonComplete;
        public readonly bool OverallPassed;
        public readonly int BaselineOnlyStates;
        public readonly int CandidateOnlyStates;
        public readonly int UncomparableStates;

        internal PowerProfileStreamCompareResult(PowerProfileStreamCompareRow[] rows,
            bool bandDefinitionsMatch, bool hasUnclassifiedSamples,
            bool comparisonComplete, bool overallPassed, int baselineOnlyStates,
            int candidateOnlyStates, int uncomparableStates)
        {
            _rows = rows == null ? new PowerProfileStreamCompareRow[0]
                : (PowerProfileStreamCompareRow[])rows.Clone();
            BandDefinitionsMatch = bandDefinitionsMatch;
            HasUnclassifiedSamples = hasUnclassifiedSamples;
            ComparisonComplete = comparisonComplete;
            OverallPassed = overallPassed;
            BaselineOnlyStates = baselineOnlyStates;
            CandidateOnlyStates = candidateOnlyStates;
            UncomparableStates = uncomparableStates;
        }

        public int RowCount { get { return _rows.Length; } }
        public PowerProfileStreamCompareRow GetRow(int index)
        {
            if (index < 0 || index >= _rows.Length) throw new ArgumentOutOfRangeException("index");
            return _rows[index];
        }
    }

    /// <summary>Per-state live A/B comparison over two contiguous segment summaries.</summary>
    public static class PowerProfileStreamCompare
    {
        public static PowerProfileStreamCompareResult Compare(
            PowerProfileStreamSummary baseline, PowerProfileStreamSummary candidate,
            double tolerancePercent)
        {
            if (baseline == null) throw new ArgumentNullException("baseline");
            if (candidate == null) throw new ArgumentNullException("candidate");
            if (!(tolerancePercent >= 0.0) || double.IsNaN(tolerancePercent)
                || double.IsInfinity(tolerancePercent))
                throw new ArgumentOutOfRangeException("tolerancePercent");

            var baselineStates = StateMap(baseline);
            var candidateStates = StateMap(candidate);
            var rows = new List<PowerProfileStreamCompareRow>();
            int baselineOnly = 0, candidateOnly = 0, uncomparable = 0;
            bool sameBands = BandDefinitionsMatch(baselineStates, candidateStates);
            bool hasUnclassified = baseline.UnclassifiedSampleCount != 0
                || candidate.UnclassifiedSampleCount != 0;

            foreach (KeyValuePair<string, PowerProfileStreamState> entry in baselineStates)
            {
                if (string.Equals(entry.Key, "unclassified", StringComparison.OrdinalIgnoreCase)) continue;
                PowerProfileStreamState other;
                if (!candidateStates.TryGetValue(entry.Key, out other))
                {
                    baselineOnly++;
                    continue;
                }
                PowerProfileStreamState first = entry.Value;
                bool comparable = first.SampleCount > 0 && other.SampleCount > 0
                    && Finite(first.MeanAmps) && first.MeanAmps >= 0.0
                    && Finite(other.MeanAmps) && other.MeanAmps >= 0.0
                    && first.MinAmps == other.MinAmps && first.MaxAmps == other.MaxAmps;
                double delta = double.NaN;
                if (comparable)
                {
                    if (first.MeanAmps == 0.0)
                        delta = other.MeanAmps == 0.0 ? 0.0 : double.PositiveInfinity;
                    else
                    {
                        double change = other.MeanAmps - first.MeanAmps;
                        delta = change / first.MeanAmps * 100.0;
                        if (double.IsNaN(delta)) comparable = false;
                    }
                }
                if (!comparable) uncomparable++;
                rows.Add(new PowerProfileStreamCompareRow(entry.Key,
                    first.MeanAmps, other.MeanAmps, comparable, delta,
                    comparable && delta <= tolerancePercent));
            }
            foreach (KeyValuePair<string, PowerProfileStreamState> entry in candidateStates)
                if (!string.Equals(entry.Key, "unclassified", StringComparison.OrdinalIgnoreCase)
                    && !baselineStates.ContainsKey(entry.Key)) candidateOnly++;

            bool complete = sameBands && !hasUnclassified && rows.Count > 0
                && baselineOnly == 0 && candidateOnly == 0 && uncomparable == 0;
            bool passed = complete;
            foreach (PowerProfileStreamCompareRow row in rows)
                if (!row.Pass) passed = false;
            return new PowerProfileStreamCompareResult(rows.ToArray(), sameBands,
                hasUnclassified, complete, passed, baselineOnly, candidateOnly,
                uncomparable);
        }

        private static Dictionary<string, PowerProfileStreamState> StateMap(
            PowerProfileStreamSummary summary)
        {
            if (summary.StateCount < 1 || summary.TotalSampleCount < 0
                || summary.UnclassifiedSampleCount < 0)
                throw new ArgumentException("A live profile summary has invalid coverage.");
            var result = new Dictionary<string, PowerProfileStreamState>(StringComparer.OrdinalIgnoreCase);
            long count = 0L;
            for (int i = 0; i < summary.StateCount; i++)
            {
                PowerProfileStreamState state = summary.GetState(i);
                if (state == null || string.IsNullOrWhiteSpace(state.Name)
                    || state.SampleCount < 0 || result.ContainsKey(state.Name))
                    throw new ArgumentException("A live profile summary has an invalid or duplicate state.");
                if (!string.Equals(state.Name, "unclassified", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Finite(state.MinAmps) || !Finite(state.MaxAmps)
                        || state.MinAmps > state.MaxAmps)
                        throw new ArgumentException("A live profile band has invalid bounds.");
                    count += state.SampleCount;
                }
                else
                {
                    if (state.SampleCount != summary.UnclassifiedSampleCount)
                        throw new ArgumentException("Unclassified counts disagree in the live profile summary.");
                    count += state.SampleCount;
                }
                result.Add(state.Name, state);
            }
            if (count != summary.TotalSampleCount)
                throw new ArgumentException("The live profile state counts do not match total coverage.");
            return result;
        }

        private static bool BandDefinitionsMatch(
            Dictionary<string, PowerProfileStreamState> left,
            Dictionary<string, PowerProfileStreamState> right)
        {
            if (left.Count <= 1 || right.Count != left.Count) return false;
            foreach (KeyValuePair<string, PowerProfileStreamState> entry in left)
            {
                if (string.Equals(entry.Key, "unclassified", StringComparison.OrdinalIgnoreCase)) continue;
                PowerProfileStreamState other;
                if (!right.TryGetValue(entry.Key, out other)
                    || string.Equals(other.Name, "unclassified", StringComparison.OrdinalIgnoreCase)
                    || entry.Value.MinAmps != other.MinAmps
                    || entry.Value.MaxAmps != other.MaxAmps) return false;
            }
            return true;
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
