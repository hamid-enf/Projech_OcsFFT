using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ElectrothermalMapLimitResult
    {
        public string Name { get; internal set; }
        public bool Defined { get; internal set; }
        public bool Passed { get; internal set; }
        public double? MinimumObserved { get; internal set; }
        public double? MaximumObserved { get; internal set; }
        public double? WorstMargin { get; internal set; }
        public double? WorstFrequencyHz { get; internal set; }
        public int EvaluatedSamples { get; internal set; }
        public int UndefinedSamples { get; internal set; }
        public string Qualification { get; internal set; }
    }
    internal static class ElectrothermalMapLimits
    {
        internal static string Unit(ElectrothermalMapMetric metric)
        {
            switch (metric)
            {
                case ElectrothermalMapMetric.TemperatureKelvin:
                case ElectrothermalMapMetric.RiseKelvin:
                    return "K";
                case ElectrothermalMapMetric.DissipationWatts:
                    return "W";
                case ElectrothermalMapMetric.OutputMagnitudeVolts:
                case ElectrothermalMapMetric.ComplexChangeVolts:
                    return "V";
                case ElectrothermalMapMetric.RelativeComplexChangePercent:
                    return "%";
                default:
                    throw new ArgumentException("Unknown operating-map metric.");
            }
        }
        internal static bool IsThermal(ElectrothermalMapMetric metric)
        {
            return metric == ElectrothermalMapMetric.TemperatureKelvin || metric == ElectrothermalMapMetric.RiseKelvin ||
                metric == ElectrothermalMapMetric.DissipationWatts;
        }
        internal static double ThermalValue(ElectrothermalMapThermalObservation row, ElectrothermalMapMetric metric)
        {
            switch (metric)
            {
                case ElectrothermalMapMetric.TemperatureKelvin:
                    return row.TemperatureKelvin;
                case ElectrothermalMapMetric.RiseKelvin:
                    return row.RiseKelvin;
                case ElectrothermalMapMetric.DissipationWatts:
                    return row.PowerWatts;
                default:
                    throw new ArgumentException("Response metric cannot be read from a thermal observation.");
            }
        }
        internal static double? ResponseValue(ElectrothermalMapResponse row, ElectrothermalMapMetric metric)
        {
            switch (metric)
            {
                case ElectrothermalMapMetric.OutputMagnitudeVolts:
                    return row.HeatedMagnitude;
                case ElectrothermalMapMetric.ComplexChangeVolts:
                    return row.ComplexChangeVolts;
                case ElectrothermalMapMetric.RelativeComplexChangePercent:
                    return row.RelativeComplexChangePercent;
                default:
                    throw new ArgumentException("Thermal metric cannot be read from a frequency response.");
            }
        }
        private static void Observe(ElectrothermalMapLimitResult result, ElectrothermalMapLimit limit,
            double? value, double? frequency)
        {
            if (!value.HasValue)
            {
                result.UndefinedSamples++;
                return;
            }
            if (!double.IsFinite(value.Value))
                throw new ArgumentException("Nonfinite operating-map limit observation.");
            result.EvaluatedSamples++;
            result.MinimumObserved = !result.MinimumObserved.HasValue ? value : Math.Min(result.MinimumObserved.Value, value.Value);
            result.MaximumObserved = !result.MaximumObserved.HasValue ? value : Math.Max(result.MaximumObserved.Value, value.Value);
            double margin = limit.Minimum.HasValue ? value.Value - limit.Minimum.Value : limit.Maximum.Value - value.Value;
            if (limit.Maximum.HasValue)
                margin = Math.Min(margin, limit.Maximum.Value - value.Value);
            margin = ElectrothermalMapCircuit.Finite(margin, "limit margin");
            if (!result.WorstMargin.HasValue || margin < result.WorstMargin.Value)
            {
                result.WorstMargin = margin;
                result.WorstFrequencyHz = frequency;
            }
        }
        internal static IReadOnlyList<ElectrothermalMapLimitResult> Evaluate(ElectrothermalMapScenario scenario,
            IReadOnlyList<ElectrothermalMapLimit> limits)
        {
            var results = new List<ElectrothermalMapLimitResult>();
            foreach (var limit in limits)
            {
                var result = new ElectrothermalMapLimitResult { Name = limit.Name };
                if (IsThermal(limit.Metric))
                {
                    bool found = false;
                    foreach (var row in scenario.Thermal)
                        if (row.Component == limit.Owner)
                        {
                            if (found)
                                throw new ArgumentException("Duplicate thermal owner when evaluating map limits.");
                            found = true;
                            Observe(result, limit, ThermalValue(row, limit.Metric), null);
                        }
                    if (!found)
                        throw new ArgumentException("Map limit owner has no mixed thermal state: " + limit.Owner);
                }
                else
                {
                    foreach (var row in scenario.Responses)
                        Observe(result, limit, ResponseValue(row, limit.Metric), row.FrequencyHz);
                }
                result.Defined = result.UndefinedSamples == 0 && result.EvaluatedSamples > 0;
                result.Passed = result.Defined && result.WorstMargin.Value >= 0;
                result.Qualification = !result.Defined ? "Undefined response ratio below explicit reference floor; not pass" :
                    result.Passed ? "Pass at sampled conditions only; not interval certification" :
                    "At least one sampled observation violates explicit bound";
                results.Add(result);
            }
            return results.AsReadOnly();
        }
        internal static ElectrothermalMapLimitResult Find(ElectrothermalMapScenario scenario, string name)
        {
            foreach (var result in scenario.LimitResults)
                if (result.Name == name)
                    return result;
            throw new ArgumentException("Missing map limit result: " + name);
        }
    }
}
