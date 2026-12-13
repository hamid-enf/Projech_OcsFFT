using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class MapExtremaOptimizationTests
    {
        internal static void Run()
        {
            var a = new ComponentInstanceId("a"); var b = new ComponentInstanceId("b");
            var scenarios = new List<ElectrothermalMapScenario>();
            for (int i = 0; i < 5; i++)
            {
                var rows = new List<ElectrothermalMapThermalObservation>
                {
                    new ElectrothermalMapThermalObservation { Component = b, TemperatureKelvin = 310 - i, RiseKelvin = 10 - i, PowerWatts = .125 },
                    new ElectrothermalMapThermalObservation { Component = a, TemperatureKelvin = 300 + i, RiseKelvin = i, PowerWatts = i * .125 }
                };
                // Extrema historically counts all duplicate-owner observations;
                // preserve this behavior even when higher-level validation refuses them.
                if (i == 2) rows.Add(new ElectrothermalMapThermalObservation { Component = a, TemperatureKelvin = 350, RiseKelvin = 50, PowerWatts = .25 });
                var responses = new[] { new ElectrothermalMapResponse { FrequencyHz = 10, HeatedMagnitude = 1,
                    ComplexChangeVolts = i * .125, RelativeComplexChangePercent = i == 2 ? (double?)null : i },
                    new ElectrothermalMapResponse { FrequencyHz = 100, HeatedMagnitude = 1,
                    ComplexChangeVolts = .25, RelativeComplexChangePercent = .5 } };
                scenarios.Add(new ElectrothermalMapScenario { Index = i, Thermal = rows.AsReadOnly(), Responses = responses });
            }
            var report = new ElectrothermalMapReport { Scenarios = scenarios.AsReadOnly() };
            var actual = ElectrothermalMapDiagnostics.Extrema(report, default(CancellationToken));
            var expected = Legacy(report, default(CancellationToken));
            bool same = actual.Count == expected.Count;
            for (int i = 0; same && i < actual.Count; i++)
            {
                var x = actual[i]; var y = expected[i];
                same &= x.Metric == y.Metric && x.Owner == y.Owner && x.Minimum == y.Minimum && x.Maximum == y.Maximum &&
                    x.MinimumScenario == y.MinimumScenario && x.MaximumScenario == y.MaximumScenario &&
                    x.MinimumFrequencyHz == y.MinimumFrequencyHz && x.MaximumFrequencyHz == y.MaximumFrequencyHz &&
                    x.DefinedSamples == y.DefinedSamples && x.UndefinedSamples == y.UndefinedSamples;
            }
            bool cancelled = false;
            try { ElectrothermalMapDiagnostics.Extrema(report, new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            scenarios[4].Thermal = new[] { new ElectrothermalMapThermalObservation { Component = b } };
            bool refused = false;
            try { ElectrothermalMapDiagnostics.Extrema(report, default(CancellationToken)); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(same && cancelled && refused,
                "indexed map extrema: original owner/metric/tie order, duplicate observations, undefined samples and topology/cancellation refusals retained");
        }
        // Pre-index implementation retained only as a test oracle.
        private static void Observe(ElectrothermalMapExtremum result, double? value, int scenario, double? frequency)
        {
            if (!value.HasValue)
            {
                result.UndefinedSamples++;
                return;
            }
            if (!double.IsFinite(value.Value))
                throw new ArgumentException("Nonfinite operating-map extremum candidate.");
            if (result.DefinedSamples == 0 || value.Value < result.Minimum)
            {
                result.Minimum = value.Value;
                result.MinimumScenario = scenario;
                result.MinimumFrequencyHz = frequency;
            }
            if (result.DefinedSamples == 0 || value.Value > result.Maximum)
            {
                result.Maximum = value.Value;
                result.MaximumScenario = scenario;
                result.MaximumFrequencyHz = frequency;
            }
            result.DefinedSamples++;
        }
        private static IReadOnlyList<ElectrothermalMapExtremum> Legacy(ElectrothermalMapReport report, CancellationToken token)
        {
            var result = new List<ElectrothermalMapExtremum>();
            foreach (var metric in new[] { ElectrothermalMapMetric.TemperatureKelvin, ElectrothermalMapMetric.RiseKelvin,
                ElectrothermalMapMetric.DissipationWatts })
                foreach (var owner in report.Scenarios[0].Thermal)
                {
                    var summary = new ElectrothermalMapExtremum { Metric = metric, Owner = owner.Component };
                    foreach (var scenario in report.Scenarios)
                    {
                        token.ThrowIfCancellationRequested();
                        bool found = false;
                        foreach (var row in scenario.Thermal)
                            if (row.Component == owner.Component)
                            {
                                found = true;
                                Observe(summary, ElectrothermalMapLimits.ThermalValue(row, metric), scenario.Index, null);
                            }
                        if (!found)
                            throw new ArgumentException("Operating-map thermal topology changed between scenarios.");
                    }
                    result.Add(summary);
                }
            foreach (var metric in new[] { ElectrothermalMapMetric.OutputMagnitudeVolts, ElectrothermalMapMetric.ComplexChangeVolts,
                ElectrothermalMapMetric.RelativeComplexChangePercent })
            {
                var summary = new ElectrothermalMapExtremum { Metric = metric };
                foreach (var scenario in report.Scenarios)
                    foreach (var response in scenario.Responses)
                    {
                        token.ThrowIfCancellationRequested();
                        Observe(summary, ElectrothermalMapLimits.ResponseValue(response, metric), scenario.Index, response.FrequencyHz);
                    }
                result.Add(summary);
            }
            return result.AsReadOnly();
        }
    }
}
