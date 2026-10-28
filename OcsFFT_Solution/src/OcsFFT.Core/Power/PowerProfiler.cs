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
//   4. A/B COMPARE — per-state mean-current deltas against a tolerance
//      (a regression FAILS; an IMPROVEMENT passes — power going down is
//      never a failure). One-sided states are reported, not judged.
//
// All values are base SI (A, s, C, J); capacity is the engineering
// mAh. Every refusal is plain-language. Goldens were mirrored in
// Python BEFORE this file was written (catch #22).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Power
{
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
        /// <summary>0 when no voltage was supplied (not computed).</summary>
        public double EnergyJoules;
        public List<PowerStateStats> States = new List<PowerStateStats>();
        public List<PowerSegment> Segments = new List<PowerSegment>();
        public int UnclassifiedCount;
        public double UnclassifiedChargeCoulombs;
    }

    /// <summary>The profiler core.</summary>
    public static class PowerProfiler
    {
        /// <summary>Classify + integrate a current capture (amps).</summary>
        public static PowerProfile Analyze(double[] amps, double sampleRateHz,
            IList<PowerBand> bands, double voltageVolts)
        {
            if (amps == null || amps.Length == 0)
            {
                throw new ArgumentException("The current capture is empty.");
            }
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (voltageVolts < 0) throw new ArgumentOutOfRangeException("voltageVolts",
                "The supply voltage cannot be negative.");
            ValidateBands(bands);
            foreach (double value in amps)
            {
                // R77 (S17c2-05's family): "finite everywhere" rejects
                // Infinity too — it used to walk past a NaN-only check.
                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    throw new ArgumentException("The capture holds a non-finite sample — " +
                        "a current profile must be finite everywhere.");
                }
            }

            double dt = 1.0 / sampleRateHz;
            var profile = new PowerProfile
            {
                SampleRateHz = sampleRateHz,
                SampleCount = amps.Length,
                DurationSeconds = amps.Length * dt
            };

            // per-state accumulators (walk once, in sample order)
            var stats = new Dictionary<string, PowerStateStats>();
            var sums = new Dictionary<string, double>();
            PowerSegment current = null;

            for (int i = 0; i < amps.Length; i++)
            {
                double value = amps[i];
                string state = Classify(bands, value);
                if (state == null)
                {
                    profile.UnclassifiedCount++;
                    profile.UnclassifiedChargeCoulombs += value * dt;
                    current = null;   // a gap ends the running segment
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
                row.DurationSeconds += dt;
                row.ChargeCoulombs += value * dt;
                sums[state] += value;

                if (current == null || current.State != state)
                {
                    current = new PowerSegment
                    {
                        State = state,
                        StartIndex = i,
                        DurationSeconds = 0.0,
                        ChargeCoulombs = 0.0
                    };
                    profile.Segments.Add(current);
                    row.SegmentCount++;
                }
                current.EndIndexInclusive = i;
                current.DurationSeconds += dt;
                current.ChargeCoulombs += value * dt;
            }

            foreach (KeyValuePair<string, PowerStateStats> entry in stats)
            {
                entry.Value.MeanAmps = sums[entry.Key] / entry.Value.SampleCount;
                profile.States.Add(entry.Value);
                profile.TotalChargeCoulombs += entry.Value.ChargeCoulombs;
            }
            profile.TotalChargeCoulombs += profile.UnclassifiedChargeCoulombs;
            profile.MeanAmps = profile.TotalChargeCoulombs / profile.DurationSeconds;
            if (voltageVolts > 0)
            {
                profile.EnergyJoules = profile.TotalChargeCoulombs * voltageVolts;
            }
            return profile;
        }

        /// <summary>Shunt conversion: volts -> amps (amps = volts / ohms).</summary>
        public static double[] FromShunt(double[] volts, double shuntOhms)
        {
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
            return amps;
        }

        private static void ValidateBands(IList<PowerBand> bands)
        {
            if (bands == null || bands.Count == 0)
            {
                throw new ArgumentException("Define at least one current band " +
                    "(e.g. sleep / active).");
            }
            var sorted = new List<PowerBand>(bands);
            sorted.Sort(delegate(PowerBand x, PowerBand y) { return x.MinAmps.CompareTo(y.MinAmps); });
            for (int i = 0; i < sorted.Count; i++)
            {
                PowerBand band = sorted[i];
                if (band == null || string.IsNullOrEmpty(band.Name))
                {
                    throw new ArgumentException("Every band needs a name.");
                }
                if (double.IsNaN(band.MinAmps) || double.IsNaN(band.MaxAmps)
                    || band.MinAmps > band.MaxAmps)
                {
                    throw new ArgumentException("Band '" + band.Name
                        + "' has an invalid range (min must be <= max).");
                }
                if (i > 0 && band.MinAmps <= sorted[i - 1].MaxAmps)
                {
                    throw new ArgumentException("Bands '" + sorted[i - 1].Name
                        + "' and '" + band.Name + "' overlap — bands must be disjoint " +
                        "(a sample must belong to exactly one state).");
                }
            }
        }

        private static string Classify(IList<PowerBand> bands, double value)
        {
            foreach (PowerBand band in bands)
            {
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
            if (eventsPerDay < 0 || double.IsNaN(eventsPerDay))
            {
                throw new ArgumentOutOfRangeException("eventsPerDay",
                    "The event rate must be >= 0.");
            }
            if (chargePerEventCoulombs < 0 || double.IsNaN(chargePerEventCoulombs))
            {
                throw new ArgumentOutOfRangeException("chargePerEventCoulombs",
                    "The charge per event must be >= 0.");
            }
            return sleepAmps + eventsPerDay * chargePerEventCoulombs / 86400.0;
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
            double capacityCoulombs = capacityMah / 1000.0 * 3600.0;
            return capacityCoulombs / (averageAmps * 86400.0);
        }
    }

    /// <summary>One A/B row (a state compared across two profiles).</summary>
    public sealed class PowerCompareRow
    {
        public string State;
        public double BaselineMeanAmps;
        public double CandidateMeanAmps;
        /// <summary>(candidate - baseline) / baseline × 100; +∞ when the
        /// baseline was zero and the candidate is not.</summary>
        public double DeltaPercent;
        public bool Pass;
    }

    /// <summary>The firmware power-regression verdict.</summary>
    public sealed class PowerCompareResult
    {
        public List<PowerCompareRow> Rows = new List<PowerCompareRow>();
        public bool OverallPassed;
        public int BaselineOnlyStates;
        public int CandidateOnlyStates;
    }

    /// <summary>Baseline vs candidate: per-state mean-current regression check.</summary>
    public static class PowerCompare
    {
        /// <summary>A state REGRESSES when its mean current rose by more
        /// than tolerancePercent. A decrease always passes (power going
        /// down is an improvement, never a failure). States present on
        /// only one side are counted, not judged.</summary>
        public static PowerCompareResult Compare(PowerProfile baseline,
            PowerProfile candidate, double tolerancePercent)
        {
            if (baseline == null) throw new ArgumentNullException("baseline");
            if (candidate == null) throw new ArgumentNullException("candidate");
            if (!(tolerancePercent >= 0) || double.IsInfinity(tolerancePercent))
            {
                throw new ArgumentOutOfRangeException("tolerancePercent",
                    "The tolerance must be >= 0 %.");
            }

            var result = new PowerCompareResult();
            var baselineStates = new Dictionary<string, PowerStateStats>();
            foreach (PowerStateStats row in baseline.States)
            {
                baselineStates[row.State] = row;
            }
            var candidateStates = new Dictionary<string, PowerStateStats>();
            foreach (PowerStateStats row in candidate.States)
            {
                candidateStates[row.State] = row;
            }

            foreach (KeyValuePair<string, PowerStateStats> entry in baselineStates)
            {
                PowerStateStats other;
                if (!candidateStates.TryGetValue(entry.Key, out other))
                {
                    result.BaselineOnlyStates++;
                    continue;
                }
                double delta;
                if (entry.Value.MeanAmps == 0)
                {
                    delta = other.MeanAmps == 0 ? 0.0 : double.PositiveInfinity;
                }
                else
                {
                    delta = (other.MeanAmps - entry.Value.MeanAmps)
                        / entry.Value.MeanAmps * 100.0;
                }
                result.Rows.Add(new PowerCompareRow
                {
                    State = entry.Key,
                    BaselineMeanAmps = entry.Value.MeanAmps,
                    CandidateMeanAmps = other.MeanAmps,
                    DeltaPercent = delta,
                    Pass = delta <= tolerancePercent
                });
            }
            foreach (KeyValuePair<string, PowerStateStats> entry in candidateStates)
            {
                if (!baselineStates.ContainsKey(entry.Key)) result.CandidateOnlyStates++;
            }
            result.OverallPassed = result.BaselineOnlyStates == 0
                && result.CandidateOnlyStates == 0;
            foreach (PowerCompareRow row in result.Rows)
            {
                if (!row.Pass) result.OverallPassed = false;
            }
            return result;
        }
    }
}
