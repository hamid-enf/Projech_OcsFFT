// Generated TEST-ONLY instrumented copies; not product Core.
// =====================================================================
// ENF OcsFFT — Core / Power / PowerProfiler.cs
// ---------------------------------------------------------------------------
// R127 (Epoch 3.6): the IoT POWER-PROFILER pack — the Otii/Joulescope
// workflow on our hardware. Four honest primitives over a CURRENT
// capture (amps; from a shunt via FromShunt):
//
//   1. STATE CLASSIFICATION — disjoint current bands (sleep / active /
//      wake / …). A sample outside EVERY band is "unclassified":
//      counted and charged separately, NEVER silently lumped into a
//      state. Maximal same-state runs become segments.
//   2. CHARGE & ENERGY — rectangular integration (i·Δt per sample,
//      Δt = 1/fs); energy at a constant supply voltage (E = Q·V).
//   3. BATTERY LIFE — the research-standard event model:
//      avg = sleep + (events/day × charge/event) / 86400,
//      life = capacity / (avg · 86400).
//   4. A/B COMPARE — per-state mean-current deltas against a tolerance.
//      Comparable means must be nonnegative and use matching named bands;
//      complete coverage is required for PASS. One-sided states are not
//      judged. This does not judge dwell time or total power.
//
// All values are base SI (A, s, C, J); capacity is the engineering
// mAh. Every refusal is plain-language. Goldens were mirrored in
// Python BEFORE this file was written (catch #22).
// =====================================================================

using System;
using System.Threading;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.ProfilerInstrumented
{
    public static class ProfilerInstrumentation
    {
        public static Action<string, int> Callback;
        public static void Hit(string phase, int index) { Action<string, int> hook = Callback; if (hook != null) hook(phase, index); }
    }
    /// <summary>One current band (a named state). Bounds are inclusive.</summary>
    public sealed class PowerBand
    {
        public string Name;
        public double MinAmps;
        public double MaxAmps;

        public PowerBand(string name, double minAmps, double maxAmps)
        {
            Name = name;
            MinAmps = minAmps;
            MaxAmps = maxAmps;
        }
    }

    /// <summary>One maximal same-state run.</summary>
    public sealed class PowerSegment
    {
        public string State;
        public int StartIndex;
        public int EndIndexInclusive;
        public double DurationSeconds;
        public double MeanAmps;
        public double ChargeCoulombs;
    }

    /// <summary>Aggregated statistics for one state.</summary>
    public sealed class PowerStateStats
    {
        public string State;
        public int SampleCount;
        public double DurationSeconds;
        public double MeanAmps;
        public double ChargeCoulombs;
        public int SegmentCount;
    }

    /// <summary>The profile of one current capture.</summary>
    public sealed class PowerProfile
    {
        public double SampleRateHz;
        public int SampleCount;
        public double DurationSeconds;
        public double MeanAmps;
        public double TotalChargeCoulombs;
        /// <summary>Energy is computed only for a positive supplied voltage.
        /// A real zero or negative energy is distinct from not computed.</summary>
        public bool HasEnergy;
        public double EnergyJoules;
        public List<PowerStateStats> States = new List<PowerStateStats>();
        public List<PowerSegment> Segments = new List<PowerSegment>();
        public int UnclassifiedCount;
        public double UnclassifiedChargeCoulombs;

        // Private to the assembly: the ranges used for classification are
        // copied at analysis time, not read again from mutable input bands.
        // Callers must not mutate the profile or its public lists before A/B.
        internal readonly List<PowerBand> BandSnapshot = new List<PowerBand>();
    }

    /// <summary>The profiler core.</summary>
    public static class PowerProfiler
    {
        /// <summary>Maximum number of retained runs; analysis refuses a
        /// capture requiring more instead of silently omitting segments.
        /// This does not bound the memory needed to load a capture.</summary>
        public const int MaxSegments = 200000;

        /// <summary>Classify + integrate a current capture (amps).
        /// Inputs must remain unchanged during this call. Out-of-range
        /// intermediate results are refused rather than published as zero,
        /// infinity or NaN; ordinary floating-point rounding still applies.</summary>
        public static PowerProfile Analyze(double[] amps, double sampleRateHz,
            IList<PowerBand> bands, double voltageVolts)
        {
            return Analyze(amps, sampleRateHz, bands, voltageVolts, CancellationToken.None);
        }

        /// <summary>As Analyze, with cooperative cancellation. The samples and
        /// bands must remain unchanged during this call. No partial profile is
        /// returned. Band sorting itself is not interruptible; cancellation has
        /// no guaranteed time bound.</summary>
        public static PowerProfile Analyze(double[] amps, double sampleRateHz,
            IList<PowerBand> bands, double voltageVolts, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (amps == null || amps.Length == 0)
                throw new ArgumentException("The current capture is empty.");
            if (!(sampleRateHz > 0) || !IsFinite(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz", "The sample rate must be finite and > 0.");
            if (!(voltageVolts >= 0) || !IsFinite(voltageVolts))
                throw new ArgumentOutOfRangeException("voltageVolts", "The supply voltage must be finite and >= 0.");
            List<PowerBand> checkedBands = SnapshotBands(bands, cancellationToken);
            for (int i = 0; i < amps.Length; i++)
            {
                if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("finite", i); cancellationToken.ThrowIfCancellationRequested(); }
                double value = amps[i];
                if (!IsFinite(value))
                    throw new ArgumentException("The capture holds a non-finite sample — a current profile must be finite everywhere.");
            }

            double dt = CheckedQuotient(1.0, sampleRateHz, "sample interval");
            var profile = new PowerProfile
            {
                SampleRateHz = sampleRateHz,
                SampleCount = amps.Length,
                DurationSeconds = CheckedProduct(amps.Length, dt, "capture duration"),
                HasEnergy = voltageVolts > 0
            };
            profile.BandSnapshot.AddRange(checkedBands);

            // Per-state and per-segment accumulators preserve sample order.
            var stats = new Dictionary<string, PowerStateStats>();
            var sums = new Dictionary<string, double>();
            PowerSegment current = null;
            for (int i = 0; i < amps.Length; i++)
            {
                if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("samples", i); cancellationToken.ThrowIfCancellationRequested(); }
                double value = amps[i];
                double charge = CheckedProduct(value, dt, "sample charge");
                string state = Classify(checkedBands, value, cancellationToken);
                if (state == null)
                {
                    profile.UnclassifiedCount++;
                    profile.UnclassifiedChargeCoulombs = CheckedSum(
                        profile.UnclassifiedChargeCoulombs, charge, "unclassified charge");
                    current = null;
                    continue;
                }
                PowerStateStats row;
                if (!stats.TryGetValue(state, out row))
                {
                    row = new PowerStateStats { State = state };
                    stats[state] = row;
                    sums[state] = 0.0;
                }
                row.SampleCount++;
                row.DurationSeconds = CheckedSum(row.DurationSeconds, dt, "state duration");
                row.ChargeCoulombs = CheckedSum(row.ChargeCoulombs, charge, "state charge");
                sums[state] = CheckedSum(sums[state], value, "state current sum");

                if (current == null || current.State != state)
                {
                    if (profile.Segments.Count >= MaxSegments)
                        throw new ArgumentException("The capture exceeds the profiler limit of " + MaxSegments
                            + " segments; no partial profile is returned.");
                    current = new PowerSegment { State = state, StartIndex = i };
                    profile.Segments.Add(current);
                    row.SegmentCount++;
                }
                current.EndIndexInclusive = i;
                current.DurationSeconds = CheckedSum(current.DurationSeconds, dt, "segment duration");
                current.ChargeCoulombs = CheckedSum(current.ChargeCoulombs, charge, "segment charge");
            }
            int finished = 0;
            foreach (PowerSegment segment in profile.Segments)
            {
                if ((finished++ & 1023) == 0) { ProfilerInstrumentation.Hit("segments", finished - 1); cancellationToken.ThrowIfCancellationRequested(); }
                segment.MeanAmps = CheckedQuotient(segment.ChargeCoulombs, segment.DurationSeconds, "segment mean");
            }
            finished = 0;
            foreach (KeyValuePair<string, PowerStateStats> entry in stats)
            {
                if ((finished++ & 1023) == 0) { ProfilerInstrumentation.Hit("states", finished - 1); cancellationToken.ThrowIfCancellationRequested(); }
                entry.Value.MeanAmps = CheckedQuotient(sums[entry.Key], entry.Value.SampleCount, "state mean");
                profile.States.Add(entry.Value);
                profile.TotalChargeCoulombs = CheckedSum(profile.TotalChargeCoulombs,
                    entry.Value.ChargeCoulombs, "total charge");
            }
            profile.TotalChargeCoulombs = CheckedSum(profile.TotalChargeCoulombs,
                profile.UnclassifiedChargeCoulombs, "total charge");
            profile.MeanAmps = CheckedQuotient(profile.TotalChargeCoulombs,
                profile.DurationSeconds, "profile mean");
            if (profile.HasEnergy)
                profile.EnergyJoules = CheckedProduct(profile.TotalChargeCoulombs, voltageVolts, "energy");
            ProfilerInstrumentation.Hit("finish", amps.Length);
            cancellationToken.ThrowIfCancellationRequested();
            return profile;
        }

        /// <summary>Shunt conversion: volts -> amps (amps = volts / ohms).</summary>
        public static double[] FromShunt(double[] volts, double shuntOhms)
        {
            return FromShunt(volts, shuntOhms, CancellationToken.None);
        }

        /// <summary>Cooperatively cancellable shunt conversion. The input must
        /// stay unchanged throughout the call; no partial array is returned.
        /// Cancellation is observed at checkpoints, not guaranteed by time.</summary>
        public static double[] FromShunt(double[] volts, double shuntOhms, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (volts == null || volts.Length == 0)
            {
                throw new ArgumentException("The voltage capture is empty.");
            }
            if (!(shuntOhms > 0) || double.IsInfinity(shuntOhms))
            {
                throw new ArgumentOutOfRangeException("shuntOhms",
                    "The shunt resistance must be > 0.");
            }
            var amps = new double[volts.Length];
            for (int i = 0; i < volts.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (double.IsNaN(volts[i]) || double.IsInfinity(volts[i]))
                {
                    throw new ArgumentException("The shunt capture holds a non-finite sample at index " + i + ".");
                }
                double value = volts[i] / shuntOhms;
                if (double.IsNaN(value) || double.IsInfinity(value)
                    || (volts[i] != 0.0 && value == 0.0))
                {
                    throw new ArgumentException("The shunt conversion is outside the supported numeric range at index " + i + ".");
                }
                amps[i] = value;
            }
            cancellationToken.ThrowIfCancellationRequested();
            return amps;
        }

        internal static PowerBand[] SnapshotBandsForStream(IList<PowerBand> bands)
        {
            return SnapshotBands(bands, CancellationToken.None).ToArray();
        }

        private static List<PowerBand> SnapshotBands(IList<PowerBand> bands, CancellationToken cancellationToken)
        {
            if (bands == null || bands.Count == 0)
                throw new ArgumentException("Define at least one current band (e.g. sleep / active).");
            var sorted = new List<PowerBand>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int seen = 0;
            foreach (PowerBand source in bands)
            {
                if ((seen++ & 1023) == 0) { ProfilerInstrumentation.Hit("bands", seen - 1); cancellationToken.ThrowIfCancellationRequested(); }
                if (source == null || string.IsNullOrWhiteSpace(source.Name))
                    throw new ArgumentException("Every band needs a name.");
                string name = source.Name.Trim();
                if (string.Equals(name, "unclassified", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("'unclassified' is reserved for samples outside all bands.");
                if (!names.Add(name))
                    throw new ArgumentException("Band names must be unique (ignoring case): '" + name + "'.");
                if (!IsFinite(source.MinAmps) || !IsFinite(source.MaxAmps) || source.MinAmps > source.MaxAmps)
                    throw new ArgumentException("Band '" + name + "' needs finite bounds with min <= max.");
                sorted.Add(new PowerBand(name, source.MinAmps, source.MaxAmps));
            }
            cancellationToken.ThrowIfCancellationRequested();
            sorted.Sort(delegate(PowerBand x, PowerBand y) { return x.MinAmps.CompareTo(y.MinAmps); });
            ProfilerInstrumentation.Hit("sort", sorted.Count);
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 1; i < sorted.Count; i++)
            {
                if ((i & 1023) == 0) { ProfilerInstrumentation.Hit("overlap", i); cancellationToken.ThrowIfCancellationRequested(); }
                if (sorted[i].MinAmps <= sorted[i - 1].MaxAmps)
                    throw new ArgumentException("Bands '" + sorted[i - 1].Name + "' and '" + sorted[i].Name
                        + "' overlap — inclusive bands must be disjoint.");
            }
            return sorted;
        }

        internal static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static double CheckedProduct(double left, double right, string quantity)
        {
            double result = left * right;
            if (!IsFinite(result) || (left != 0.0 && right != 0.0 && result == 0.0))
                throw new ArgumentException("The " + quantity + " is outside the supported numeric range.");
            return result;
        }

        internal static double CheckedQuotient(double numerator, double denominator, string quantity)
        {
            double result = numerator / denominator;
            if (!IsFinite(result) || (numerator != 0.0 && result == 0.0))
                throw new ArgumentException("The " + quantity + " is outside the supported numeric range.");
            return result;
        }

        internal static double CheckedSum(double left, double right, string quantity)
        {
            double result = left + right;
            if (!IsFinite(result))
                throw new ArgumentException("The " + quantity + " is outside the supported numeric range.");
            return result;
        }

        private static string Classify(IList<PowerBand> bands, double value, CancellationToken cancellationToken)
        {
            int visited = 0;
            foreach (PowerBand band in bands)
            {
                if (visited != 0 && (visited & 1023) == 0) { ProfilerInstrumentation.Hit("classify", visited); cancellationToken.ThrowIfCancellationRequested(); }
                visited++;
                if (value >= band.MinAmps && value <= band.MaxAmps) return band.Name;
            }
            return null;   // unclassified — counted, never silently assigned
        }
    }

    /// <summary>The battery-life estimator (the event model).</summary>
    public static class BatteryLife
    {
        /// <summary>avg = sleep + (events/day × charge/event) / 86400 (A).</summary>
        public static double AverageCurrent(double sleepAmps, double eventsPerDay,
            double chargePerEventCoulombs)
        {
            if (sleepAmps < 0 || double.IsNaN(sleepAmps) || double.IsInfinity(sleepAmps))
            {
                throw new ArgumentOutOfRangeException("sleepAmps",
                    "The sleep current must be a finite value >= 0.");
            }
            if (eventsPerDay < 0 || !PowerProfiler.IsFinite(eventsPerDay))
            {
                throw new ArgumentOutOfRangeException("eventsPerDay",
                    "The event rate must be finite and >= 0.");
            }
            if (chargePerEventCoulombs < 0 || !PowerProfiler.IsFinite(chargePerEventCoulombs))
            {
                throw new ArgumentOutOfRangeException("chargePerEventCoulombs",
                    "The charge per event must be finite and >= 0.");
            }
            double dailyCharge = PowerProfiler.CheckedProduct(eventsPerDay, chargePerEventCoulombs, "daily event charge");
            double eventAverage = PowerProfiler.CheckedQuotient(dailyCharge, 86400.0, "event average current");
            return PowerProfiler.CheckedSum(sleepAmps, eventAverage, "average current");
        }

        /// <summary>Life in days: capacity / (avg · 86400).</summary>
        public static double EstimateDays(double capacityMah, double averageAmps)
        {
            if (!(capacityMah > 0) || double.IsInfinity(capacityMah))
            {
                throw new ArgumentOutOfRangeException("capacityMah",
                    "The battery capacity must be > 0.");
            }
            if (!(averageAmps > 0) || double.IsInfinity(averageAmps))
            {
                throw new ArgumentOutOfRangeException("averageAmps",
                    "The average current must be > 0.");
            }
            double capacityCoulombs = PowerProfiler.CheckedProduct(capacityMah, 3.6, "battery capacity in coulombs");
            double dailyCharge = PowerProfiler.CheckedProduct(averageAmps, 86400.0, "daily battery charge");
            return PowerProfiler.CheckedQuotient(capacityCoulombs, dailyCharge, "battery life");
        }
    }

    /// <summary>One A/B row (a state compared across two profiles).</summary>
    public sealed class PowerCompareRow
    {
        public string State;
        public double BaselineMeanAmps;
        public double CandidateMeanAmps;
        /// <summary>True only for identical named bands with finite,
        /// nonnegative means. Otherwise the relative verdict is not measured.</summary>
        public bool IsComparable;
        /// <summary>(candidate - baseline) / baseline × 100. Positive
        /// infinity denotes a positive candidate against zero baseline, or
        /// a relative increase too large to represent; not measured is NaN.</summary>
        public double DeltaPercent;
        public bool Pass;
    }

    /// <summary>The firmware power-regression verdict.</summary>
    public sealed class PowerCompareResult
    {
        public List<PowerCompareRow> Rows = new List<PowerCompareRow>();
        /// <summary>False for empty coverage, unclassified samples, different
        /// band definitions, one-sided states or uncomparable signed means.</summary>
        public bool ComparisonComplete;
        public bool OverallPassed;
        public bool BandDefinitionsMatch;
        public bool HasUnclassifiedSamples;
        public int UncomparableStates;
        public int BaselineOnlyStates;
        public int CandidateOnlyStates;
    }

    /// <summary>Baseline vs candidate: per-state mean-current regression check.</summary>
    public static class PowerCompare
    {
        /// <summary>Compare matching named states as relative current changes.
        /// A zero baseline and positive candidate is an unbounded increase.
        /// Negative means have no defined relative regression verdict here.
        /// An overall PASS additionally requires identical band definitions,
        /// no unclassified samples, at least one compared row, and no missing
        /// or uncomparable states. Caller must not mutate either profile.</summary>
        public static PowerCompareResult Compare(PowerProfile baseline,
            PowerProfile candidate, double tolerancePercent)
        {
            if (baseline == null) throw new ArgumentNullException("baseline");
            if (candidate == null) throw new ArgumentNullException("candidate");
            if (!(tolerancePercent >= 0) || double.IsInfinity(tolerancePercent))
                throw new ArgumentOutOfRangeException("tolerancePercent", "The tolerance must be finite and >= 0 %.");

            var baselineStates = StateMap(baseline);
            var candidateStates = StateMap(candidate);
            var baselineBands = BandMap(baseline);
            var candidateBands = BandMap(candidate);
            var result = new PowerCompareResult
            {
                BandDefinitionsMatch = SameBands(baselineBands, candidateBands),
                HasUnclassifiedSamples = baseline.UnclassifiedCount != 0 || candidate.UnclassifiedCount != 0
            };
            foreach (KeyValuePair<string, PowerStateStats> entry in baselineStates)
            {
                PowerStateStats other;
                if (!candidateStates.TryGetValue(entry.Key, out other))
                {
                    result.BaselineOnlyStates++;
                    continue;
                }
                PowerBand firstBand, secondBand;
                bool comparable = baselineBands.TryGetValue(entry.Key, out firstBand)
                    && candidateBands.TryGetValue(entry.Key, out secondBand)
                    && firstBand.MinAmps == secondBand.MinAmps && firstBand.MaxAmps == secondBand.MaxAmps
                    && PowerProfiler.IsFinite(entry.Value.MeanAmps) && entry.Value.MeanAmps >= 0.0
                    && PowerProfiler.IsFinite(other.MeanAmps) && other.MeanAmps >= 0.0;
                double delta = double.NaN;
                if (comparable)
                {
                    if (entry.Value.MeanAmps == 0.0)
                        delta = other.MeanAmps == 0.0 ? 0.0 : double.PositiveInfinity;
                    else
                        delta = (other.MeanAmps - entry.Value.MeanAmps) / entry.Value.MeanAmps * 100.0;
                }
                else result.UncomparableStates++;
                result.Rows.Add(new PowerCompareRow
                {
                    State = entry.Key,
                    BaselineMeanAmps = entry.Value.MeanAmps,
                    CandidateMeanAmps = other.MeanAmps,
                    IsComparable = comparable,
                    DeltaPercent = delta,
                    Pass = comparable && delta <= tolerancePercent
                });
            }
            foreach (KeyValuePair<string, PowerStateStats> entry in candidateStates)
                if (!baselineStates.ContainsKey(entry.Key)) result.CandidateOnlyStates++;

            result.ComparisonComplete = result.BandDefinitionsMatch && !result.HasUnclassifiedSamples
                && result.Rows.Count > 0 && result.BaselineOnlyStates == 0 && result.CandidateOnlyStates == 0
                && result.UncomparableStates == 0;
            result.OverallPassed = result.ComparisonComplete;
            foreach (PowerCompareRow row in result.Rows)
                if (!row.Pass) result.OverallPassed = false;
            return result;
        }

        private static Dictionary<string, PowerStateStats> StateMap(PowerProfile profile)
        {
            if (profile.SampleCount <= 0 || profile.UnclassifiedCount < 0 || profile.States == null)
                throw new ArgumentException("The profile has invalid sample coverage.");
            var map = new Dictionary<string, PowerStateStats>();
            long count = profile.UnclassifiedCount;
            foreach (PowerStateStats row in profile.States)
            {
                if (row == null || string.IsNullOrEmpty(row.State) || row.SampleCount <= 0 || map.ContainsKey(row.State))
                    throw new ArgumentException("The profile has an invalid or duplicate state.");
                count += row.SampleCount;
                map.Add(row.State, row);
            }
            if (count != profile.SampleCount)
                throw new ArgumentException("The profile state counts do not match its sample count.");
            return map;
        }

        private static Dictionary<string, PowerBand> BandMap(PowerProfile profile)
        {
            var map = new Dictionary<string, PowerBand>();
            foreach (PowerBand band in profile.BandSnapshot)
                map.Add(band.Name, band);
            return map;
        }

        private static bool SameBands(Dictionary<string, PowerBand> left, Dictionary<string, PowerBand> right)
        {
            if (left.Count == 0 || left.Count != right.Count) return false;
            foreach (KeyValuePair<string, PowerBand> entry in left)
            {
                PowerBand other;
                if (!right.TryGetValue(entry.Key, out other) || entry.Value.MinAmps != other.MinAmps
                    || entry.Value.MaxAmps != other.MaxAmps) return false;
            }
            return true;
        }

    }
}

namespace Enf.OcsFFT.Core.ProfilerInstrumented
{
    /// <summary>Prepared values for the chart's existing static envelope.
    /// The array belongs to this result and must not be changed before it is
    /// consumed. The original samples must stay unchanged during preparation.</summary>
    public sealed class PowerProfileTrace
    {
        public double[] Values { get; private set; }
        public int SourceCount { get; private set; }
        public int Stride { get; private set; }

        internal PowerProfileTrace(double[] values, int sourceCount, int stride)
        {
            Values = values;
            SourceCount = sourceCount;
            Stride = stride;
        }
    }

    public static class PowerProfileTraceBuilder
    {
        // At most 40,000 doubles (320,000 bytes of array payload), excluding
        // object headers, the original capture and the chart's own arrays.
        public const int MaxBuckets = 20000;

        public static PowerProfileTrace Prepare(double[] samples, int maxBuckets)
        {
            return Prepare(samples, maxBuckets, CancellationToken.None);
        }

        /// <summary>Prepare values for NativeFftChart's uniform or envelope mode:
        /// one point per sample for stride one, otherwise min then max for
        /// every bucket. It retains spikes but does not locate extrema within
        /// a bucket. Cancellation is cooperative; no partial array is returned.
        /// It does not prove the absence of unreported capture gaps.</summary>
        public static PowerProfileTrace Prepare(double[] samples, int maxBuckets,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (samples == null || samples.Length == 0)
                throw new ArgumentException("The current capture is empty.", "samples");
            if (maxBuckets < 1 || maxBuckets > MaxBuckets)
                throw new ArgumentOutOfRangeException("maxBuckets");
            int stride = (int)(((long)samples.Length + maxBuckets - 1) / maxBuckets);
            int buckets = (int)(((long)samples.Length + stride - 1) / stride);
            var values = new double[stride == 1 ? buckets : checked(buckets * 2)];
            if (stride == 1)
            {
                for (int i = 0; i < samples.Length; i++)
                {
                    if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("trace-copy", i); cancellationToken.ThrowIfCancellationRequested(); }
                    double value = samples[i];
                    if (double.IsNaN(value) || double.IsInfinity(value))
                        throw new ArgumentException("The trace contains a non-finite sample.", "samples");
                    values[i] = value;
                }
            }
            else
            {
                for (int bucket = 0; bucket < buckets; bucket++)
                {
                    int start = bucket * stride;
                    int end = (int)Math.Min((long)start + stride, samples.Length);
                    double lo = samples[start], hi = lo;
                    for (int i = start; i < end; i++)
                    {
                        if ((i & 4095) == 0) { ProfilerInstrumentation.Hit("trace-envelope", i); cancellationToken.ThrowIfCancellationRequested(); }
                        double value = samples[i];
                        if (double.IsNaN(value) || double.IsInfinity(value))
                            throw new ArgumentException("The trace contains a non-finite sample.", "samples");
                        if (value < lo) lo = value;
                        if (value > hi) hi = value;
                    }
                    values[bucket * 2] = lo;
                    values[bucket * 2 + 1] = hi;
                }
            }
            ProfilerInstrumentation.Hit("trace-finish", samples.Length);
            cancellationToken.ThrowIfCancellationRequested();
            return new PowerProfileTrace(values, samples.Length, stride);
        }
    }
}
