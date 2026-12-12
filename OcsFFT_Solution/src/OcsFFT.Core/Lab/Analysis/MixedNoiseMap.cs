using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class MixedNoiseMap
    {
        private static double Plan(ElectrothermalMapSnapshot snapshot, ElectrothermalMapRequest request,
            MixedNoiseMapSettings noise, DiodeThermalSettings thermal)
        {
            if (request.Band.Points < 3 || request.Band.Points % 2 == 0 || request.Band.StopHz <= request.Band.StartHz)
                throw new ArgumentException("Noise map needs an odd 3..257-point positive band for nested quadrature.");
            foreach (var limit in noise.Limits)
                if (limit.StartHz < request.Band.StartHz || limit.StopHz > request.Band.StopHz)
                    throw new ArgumentException("Noise-map limit band lies outside retained frequency interval: " + limit.Name);
            foreach (var diode in snapshot.Diodes)
                if (diode.Model.Emission.Typ != 1)
                    throw new ArgumentException("Mixed-noise diffusion model requires every diode's n exactly 1 before thermal solving.");
            double order = 1;
            int maximumSources = 0;
            foreach (double ambient in request.Ambient.Values)
            {
                var physical = PassiveNetwork.Compile(snapshot.Graph, snapshot.Elements, snapshot.Values, ambient);
                int branches = 0;
                int sources = 2 * snapshot.Diodes.Count;
                foreach (var element in physical.Elements)
                {
                    if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                        branches++;
                    if (element.Kind == ElementKind.Resistor && element.Primary.Typ > 0 ||
                        element.Kind == ElementKind.VoltageSource && element.SeriesResistance != null)
                        sources++;
                }
                maximumSources = Math.Max(maximumSources, sources);
                order = Math.Max(order, physical.Graph.Nets.Count + branches + 2 * snapshot.Diodes.Count);
            }
            long cells = 4L * maximumSources * request.Band.Points * request.ScenarioCount;
            long audit = (long)maximumSources * request.Band.Points * noise.AuditBands * request.ScenarioCount;
            if (maximumSources > 4096 || cells > 1000000 || audit > 16000000)
                throw new ArgumentException("Four-spectrum retained source/grid/band budget exceeded; reduce operating map.");
            double schedule = request.ScenarioCount * (100.0 * (thermal.MaximumIterations + 4) +
                2 * request.Band.Points + 2.0 * request.Band.Points * (1 + maximumSources));
            double work = schedule * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole equilibrium/AC/four-spectrum mixed-noise schedule exceeds shared 2e8 dense work budget.");
            return work;
        }
        internal static IReadOnlyList<MixedNoiseExtremum> Summarize(IReadOnlyList<MixedNoiseScenario> scenarios)
        {
            var result = new List<MixedNoiseExtremum>();
            foreach (string quantity in new[] { "heated RMS V", "signed variance change V2", "source-law allocation V2", "transfer allocation V2" })
            {
                var row = new MixedNoiseExtremum { Quantity = quantity };
                bool first = true;
                foreach (var scenario in scenarios)
                {
                    double value = quantity == "heated RMS V" ? scenario.Heated.RmsVolts :
                        quantity == "signed variance change V2" ? scenario.VarianceChange :
                        quantity == "source-law allocation V2" ? scenario.SourceLawAllocation : scenario.TransferAllocation;
                    if (first || value < row.Minimum)
                    {
                        row.Minimum = value;
                        row.MinimumScenario = scenario.ScenarioIndex;
                    }
                    if (first || value > row.Maximum)
                    {
                        row.Maximum = value;
                        row.MaximumScenario = scenario.ScenarioIndex;
                    }
                    first = false;
                }
                result.Add(row);
            }
            return result.AsReadOnly();
        }
        public static MixedNoiseMapReport Run(CircuitGraph graph, IList<LabElement> primitives, ValueMap values,
            IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications, DiodeThermalSettings thermal,
            ElectrothermalMapRequest request, MixedNoiseMapSettings noise, NetId measured, NetId reference,
            IReadOnlyList<ThermalConductanceLink> links = null, IReadOnlyList<ThermalSurfaceBoundary> surfaces = null,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (graph == null || primitives == null || values == null || diodes == null || diodes.Count == 0 ||
                specifications == null || thermal == null || request == null || noise == null)
                throw new ArgumentException("Mixed noise map requires complete circuit, thermal/operating/noise settings and diode specifications.");
            cancellation.ThrowIfCancellationRequested();
            var snapshot = ElectrothermalMapSnapshot.Create(graph, primitives, values, diodes, specifications, links, surfaces);
            double work = Plan(snapshot, request, noise, thermal);
            var operating = ElectrothermalMap.Run(snapshot.Graph, snapshot.Elements, snapshot.Values, snapshot.Diodes,
                snapshot.Specifications, thermal, request, measured, reference, snapshot.Links, snapshot.Surfaces, cancellation);
            var scenarios = new List<MixedNoiseScenario>();
            int transfers = 0;
            foreach (var point in operating.Scenarios)
            {
                cancellation.ThrowIfCancellationRequested();
                var elements = ElectrothermalMapCircuit.OverrideSource(snapshot.Elements, request.Source, point.BiasValue, request.Bias.Unit);
                var scenarioValues = ElectrothermalMapCircuit.OverrideValues(snapshot.Values, request.Source, elements);
                var physical = PassiveNetwork.Compile(snapshot.Graph, elements, scenarioValues, point.AmbientCelsius);
                var coldT = new List<double>();
                var hotT = new List<double>();
                foreach (var node in point.Equilibrium.Nodes)
                    coldT.Add(node.AmbientKelvin);
                foreach (var row in point.Equilibrium.FinalRows)
                    hotT.Add(row.SolvedKelvin);
                var cold = ElectrothermalMapCircuit.AtTemperatures(physical, snapshot.Diodes, point.Equilibrium.Nodes, coldT, cancellation);
                var hot = ElectrothermalMapCircuit.AtTemperatures(physical, snapshot.Diodes, point.Equilibrium.Nodes, hotT, cancellation);
                hot.Reproduce(point.Equilibrium);
                var plan = new MixedNoiseTransferPlan(cold, hot, point.Equilibrium, measured, reference);
                var spectra = MixedNoiseIntegration.Run(plan, request.Band, point.AmbientCelsius, noise.ReceiverPoleHz, measured, reference, cancellation);
                scenarios.Add(MixedNoiseComparison.Create(point.Index, plan.Emitters, spectra, noise, cancellation));
                transfers += plan.SolvesPerFrequency * request.Band.Points;
            }
            var report = new MixedNoiseMapReport
            {
                OperatingMap = operating,
                Settings = noise,
                Scenarios = scenarios.AsReadOnly(),
                PlannedDenseWork = work,
                TransferSolves = transfers,
                Extrema = Summarize(scenarios)
            };
            foreach (var scenario in scenarios)
                if (scenario.SampledLimitsMet)
                    report.PassedScenarios++;
                else
                    report.FailedScenarios++;
            report.Validate(cancellation);
            cancellation.ThrowIfCancellationRequested();
            return report;
        }
    }
}
