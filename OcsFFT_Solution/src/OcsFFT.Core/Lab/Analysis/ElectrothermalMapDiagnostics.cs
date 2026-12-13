using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ElectrothermalMapExtremum
    {
        public ElectrothermalMapMetric Metric { get; internal set; }
        public ComponentInstanceId Owner { get; internal set; }
        public double Minimum { get; internal set; }
        public double Maximum { get; internal set; }
        public int MinimumScenario { get; internal set; }
        public int MaximumScenario { get; internal set; }
        public double? MinimumFrequencyHz { get; internal set; }
        public double? MaximumFrequencyHz { get; internal set; }
        public int DefinedSamples { get; internal set; }
        public int UndefinedSamples { get; internal set; }
    }
    public sealed class ElectrothermalMapEdge
    {
        public string Axis { get; internal set; }
        public string LimitName { get; internal set; }
        public int LeftScenario { get; internal set; }
        public int RightScenario { get; internal set; }
        public double LeftCoordinate { get; internal set; }
        public double RightCoordinate { get; internal set; }
        public double? LeftMargin { get; internal set; }
        public double? RightMargin { get; internal set; }
        public double? SecantMarginDerivative { get; internal set; }
        public bool SignTransition { get; internal set; }
        public bool EndpointOnLimit { get; internal set; }
        public double? LinearCrossingEstimate { get; internal set; }
        public string Qualification { get; internal set; }
    }
    internal static class ElectrothermalMapDiagnostics
    {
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
        internal static IReadOnlyList<ElectrothermalMapExtremum> Extrema(ElectrothermalMapReport report, CancellationToken token)
        {
            var result = new List<ElectrothermalMapExtremum>();
            var thermalRows = new Dictionary<ComponentInstanceId, List<ElectrothermalMapThermalObservation>>[report.Scenarios.Count];
            for (int i = 0; i < report.Scenarios.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var index = new Dictionary<ComponentInstanceId, List<ElectrothermalMapThermalObservation>>();
                foreach (var row in report.Scenarios[i].Thermal)
                {
                    List<ElectrothermalMapThermalObservation> rows;
                    if (!index.TryGetValue(row.Component, out rows))
                        index.Add(row.Component, rows = new List<ElectrothermalMapThermalObservation>());
                    rows.Add(row);
                }
                thermalRows[i] = index;
            }
            foreach (var metric in new[] { ElectrothermalMapMetric.TemperatureKelvin, ElectrothermalMapMetric.RiseKelvin,
                ElectrothermalMapMetric.DissipationWatts })
                foreach (var owner in report.Scenarios[0].Thermal)
                {
                    var summary = new ElectrothermalMapExtremum { Metric = metric, Owner = owner.Component };
                    for (int i = 0; i < report.Scenarios.Count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        var scenario = report.Scenarios[i];
                        List<ElectrothermalMapThermalObservation> rows;
                        if (!thermalRows[i].TryGetValue(owner.Component, out rows))
                            throw new ArgumentException("Operating-map thermal topology changed between scenarios.");
                        // Keep every matching observation in original order,
                        // including duplicates; don't silently collapse samples.
                        foreach (var row in rows)
                            Observe(summary, ElectrothermalMapLimits.ThermalValue(row, metric), scenario.Index, null);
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
        private static ElectrothermalMapEdge Edge(ElectrothermalMapScenario left, ElectrothermalMapScenario right,
            ElectrothermalMapLimit limit, string axis, double x0, double x1)
        {
            var a = ElectrothermalMapLimits.Find(left, limit.Name);
            var b = ElectrothermalMapLimits.Find(right, limit.Name);
            var result = new ElectrothermalMapEdge
            {
                Axis = axis,
                LimitName = limit.Name,
                LeftScenario = left.Index,
                RightScenario = right.Index,
                LeftCoordinate = x0,
                RightCoordinate = x1,
                LeftMargin = a.Defined ? a.WorstMargin : null,
                RightMargin = b.Defined ? b.WorstMargin : null
            };
            if (!a.Defined || !b.Defined)
            {
                result.Qualification = "Undefined endpoint; no derivative, crossing or pass inferred";
                return result;
            }
            double y0 = a.WorstMargin.Value;
            double y1 = b.WorstMargin.Value;
            double width = x1 - x0;
            if (!double.IsFinite(width) || width <= 0)
                throw new ArgumentException("Operating-map adjacent axis coordinates must be finite and increasing.");
            result.SecantMarginDerivative = ElectrothermalMapCircuit.Finite((y1 - y0) / width, "sampled limit-margin secant");
            result.SignTransition = y0 < 0 && y1 > 0 || y0 > 0 && y1 < 0;
            result.EndpointOnLimit = y0 == 0 || y1 == 0;
            if (result.SignTransition)
            {
                double scale = Math.Max(Math.Abs(y0), Math.Abs(y1));
                double fraction = (Math.Abs(y0) / scale) / (Math.Abs(y0) / scale + Math.Abs(y1) / scale);
                result.LinearCrossingEstimate = ElectrothermalMapCircuit.Finite(x0 + fraction * width, "linear crossing estimate");
                result.Qualification = "Opposite sampled margins; linear estimate only, not solved crossing. Worst-frequency identity may switch";
            }
            else if (result.EndpointOnLimit)
            {
                result.LinearCrossingEstimate = y0 == 0 ? x0 : x1;
                result.Qualification = "Sampled endpoint on limit; interior behavior unresolved";
            }
            else
            {
                result.Qualification = "Same-side samples; cannot exclude unsampled violation, touch or multiple crossings";
            }
            return result;
        }
        internal static IReadOnlyList<ElectrothermalMapEdge> Edges(ElectrothermalMapReport report, CancellationToken token)
        {
            var result = new List<ElectrothermalMapEdge>();
            int na = report.Request.Ambient.Values.Count;
            int nb = report.Request.Bias.Values.Count;
            for (int ai = 0; ai < na; ai++)
                for (int bi = 0; bi < nb; bi++)
                {
                    token.ThrowIfCancellationRequested();
                    var left = report.Scenarios[ai * nb + bi];
                    foreach (var limit in report.Request.Limits)
                    {
                        if (bi + 1 < nb)
                        {
                            var right = report.Scenarios[ai * nb + bi + 1];
                            result.Add(Edge(left, right, limit, "bias_" + report.Request.Bias.Unit, left.BiasValue, right.BiasValue));
                        }
                        if (ai + 1 < na)
                        {
                            var right = report.Scenarios[(ai + 1) * nb + bi];
                            result.Add(Edge(left, right, limit, "ambient_degC", left.AmbientCelsius, right.AmbientCelsius));
                        }
                    }
                }
            return result.AsReadOnly();
        }
    }
}
