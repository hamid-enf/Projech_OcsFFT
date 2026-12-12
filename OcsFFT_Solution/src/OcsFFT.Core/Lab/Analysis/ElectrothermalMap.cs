using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ElectrothermalMap
    {
        private static ElectrothermalMapResponse Response(AcPoint ambient, AcPoint heated, double floor)
        {
            if (ambient.FrequencyHz != heated.FrequencyHz)
                throw new ArgumentException("Map compared frequency grids must match exactly.");
            double a = ElectrothermalMapCircuit.Magnitude(ambient.Real, ambient.Imaginary);
            double b = ElectrothermalMapCircuit.Magnitude(heated.Real, heated.Imaginary);
            double change = ElectrothermalMapCircuit.Magnitude(heated.Real - ambient.Real, heated.Imaginary - ambient.Imaginary);
            double? relative = null;
            double? db = null;
            double? phase = null;
            if (a > floor)
            {
                double ratio = change / a;
                relative = ElectrothermalMapCircuit.Finite(100 * ratio, "relative complex change");
            }
            if (a > floor && b > floor)
            {
                db = ElectrothermalMapCircuit.Finite(20 / Math.Log(10) * (Math.Log(b) - Math.Log(a)), "magnitude change dB");
                double difference = heated.PhaseDegrees - ambient.PhaseDegrees;
                if (difference > 180)
                    difference -= 360;
                if (difference <= -180)
                    difference += 360;
                phase = ElectrothermalMapCircuit.Finite(difference, "wrapped phase change");
            }
            return new ElectrothermalMapResponse
            {
                FrequencyHz = ambient.FrequencyHz,
                AmbientReal = ambient.Real,
                AmbientImaginary = ambient.Imaginary,
                HeatedReal = heated.Real,
                HeatedImaginary = heated.Imaginary,
                AmbientMagnitude = a,
                HeatedMagnitude = b,
                ComplexChangeVolts = change,
                RelativeComplexChangePercent = relative,
                MagnitudeChangeDecibels = db,
                PhaseChangeDegrees = phase
            };
        }
        private static IReadOnlyList<ElectrothermalMapResponse> Responses(ElectrothermalMapCircuit ambient,
            ElectrothermalMapCircuit heated, ElectrothermalMapRequest request, NetId measured, NetId reference, CancellationToken token)
        {
            var drives = new Dictionary<ComponentInstanceId, AcExcitation> { { request.Source, request.Drive } };
            var result = new List<ElectrothermalMapResponse>();
            var coldElements = new List<LabElement>(ambient.Bias.Elements);
            var hotElements = new List<LabElement>(heated.Bias.Elements);
            foreach (double frequency in request.Band.Frequencies())
            {
                token.ThrowIfCancellationRequested();
                AssemblyFailure failure;
                string detail;
                var cold = AcAnalysis.AtFrequency(coldElements, ambient.Physical.Graph, frequency, measured, reference,
                    out failure, out detail, drives);
                if (!cold.HasValue)
                    throw new ArgumentException("Map ambient-clamped AC solve refused at " + frequency + " Hz: " + detail);
                var hot = AcAnalysis.AtFrequency(hotElements, heated.Physical.Graph, frequency, measured, reference,
                    out failure, out detail, drives);
                if (!hot.HasValue)
                    throw new ArgumentException("Map heated AC solve refused at " + frequency + " Hz: " + detail);
                result.Add(Response(cold.Value, hot.Value, request.Band.PhaseFloorVolts));
            }
            return result.AsReadOnly();
        }
        private static IReadOnlyList<ElectrothermalMapThermalObservation> Thermal(MixedElectrothermalReport equilibrium,
            ElectrothermalMapCircuit ambient, ElectrothermalMapCircuit heated)
        {
            var result = new List<ElectrothermalMapThermalObservation>();
            var balances = equilibrium.FinalHeatBalances();
            for (int i = 0; i < equilibrium.Nodes.Count; i++)
            {
                var node = equilibrium.Nodes[i];
                var row = equilibrium.FinalRows[i];
                double thetaPath = balances[i].HeatToAmbientWatts - row.SurfaceOutWatts;
                double closure = row.PowerWatts - balances[i].HeatToAmbientWatts - row.ConductedOutWatts;
                result.Add(new ElectrothermalMapThermalObservation
                {
                    Component = node.Component,
                    Kind = node.Kind,
                    TemperatureKelvin = row.SolvedKelvin,
                    RiseKelvin = row.SolvedKelvin - node.AmbientKelvin,
                    PowerWatts = row.PowerWatts,
                    AmbientPowerWatts = ambient.Powers[i],
                    PowerChangeWatts = ElectrothermalMapCircuit.Finite(row.PowerWatts - ambient.Powers[i], "signed power change"),
                    TerminalVoltage = row.Voltage,
                    TerminalCurrent = row.Current,
                    ResistanceOhms = heated.Resistances[i],
                    AmbientResistanceOhms = ambient.Resistances[i],
                    ConductanceSiemens = heated.Conductances[i],
                    AmbientConductanceSiemens = ambient.Conductances[i],
                    ConductedOutWatts = row.ConductedOutWatts,
                    SurfaceOutWatts = row.SurfaceOutWatts,
                    ThetaPathOutWatts = ElectrothermalMapCircuit.Finite(thetaPath, "theta path heat"),
                    HeatBalanceResidualWatts = ElectrothermalMapCircuit.Finite(closure, "heat balance")
                });
            }
            return result.AsReadOnly();
        }
        private static double PlannedWork(CircuitGraph graph, IList<LabElement> primitives, ValueMap values,
            IList<DiodeElement> diodes, DiodeThermalSettings settings, ElectrothermalMapRequest request)
        {
            double maximum = 0;
            int maximumThermalNodes = 0;
            foreach (double ambient in request.Ambient.Values)
            {
                var probe = PassiveNetwork.Compile(graph, new List<LabElement>(primitives), values, ambient);
                maximumThermalNodes = Math.Max(maximumThermalNodes, probe.ThermalBindings.Count + diodes.Count);
                int branches = 0;
                foreach (var element in probe.Elements)
                    if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                        branches++;
                // Include possible expanded diode-internal series nodes in conservative order.
                double order = Math.Max(1, probe.Graph.Nets.Count + branches + 2 * diodes.Count);
                maximum = Math.Max(maximum, order);
                if (probe.ThermalBindings.Count == 0)
                    throw new ArgumentException("Mixed operating map requires an explicitly configured thermal resistor.");
            }
            long retainedThermalRows = (long)maximumThermalNodes * settings.MaximumIterations * request.ScenarioCount;
            if (retainedThermalRows > 65536)
                throw new ArgumentException("Operating-map accepted-equilibrium histories exceed 65536 retained node/iteration rows.");
            long retainedLinkRows = (long)request.ScenarioCount * settings.MaximumIterations * maximumThermalNodes * maximumThermalNodes;
            if (retainedLinkRows > 4194304)
                throw new ArgumentException("Operating-map topology/history schedule exceeds retained audit budget.");
            double solves = request.ScenarioCount * (100.0 * (settings.MaximumIterations + 2) + 2 * request.Band.Points);
            double work = solves * maximum * maximum * maximum;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Complete paired thermal/AC operating map exceeds 2e8 dense-work schedule; reduce grid/iterations/circuit size.");
            return work;
        }
        private static void Preflight(ElectrothermalMapSnapshot snapshot, ElectrothermalMapRequest request)
        {
            foreach (double bias in request.Bias.Values)
                ElectrothermalMapCircuit.OverrideSource(snapshot.Elements, request.Source, bias, request.Bias.Unit);
            foreach (double ambient in request.Ambient.Values)
            {
                var network = PassiveNetwork.Compile(snapshot.Graph, snapshot.Elements, snapshot.Values, ambient);
                var owners = new HashSet<ComponentInstanceId>();
                foreach (var binding in network.ThermalBindings)
                    if (!owners.Add(binding.Owner))
                        throw new ArgumentException("Duplicate operating-map thermal owner during preflight.");
                foreach (var spec in snapshot.Specifications)
                {
                    if (ambient + 273.15 < spec.MinimumKelvin || ambient + 273.15 > spec.MaximumKelvin)
                        throw new ArgumentException("Requested map ambient lies outside diode thermal validity: " + spec.Component);
                    if (!owners.Add(spec.Component))
                        throw new ArgumentException("Diode/resistor operating-map thermal owner collision.");
                }
                foreach (var limit in request.Limits)
                    if (!limit.Owner.IsEmpty && !owners.Contains(limit.Owner))
                        throw new ArgumentException("Operating-map limit owner has no configured thermal state: " + limit.Owner);
                if (owners.Count > 64)
                    throw new ArgumentException("Operating map exceeds 64 configured thermal nodes.");
            }
        }
        public static ElectrothermalMapReport Run(CircuitGraph graph, IList<LabElement> primitives, ValueMap values,
            IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications,
            DiodeThermalSettings settings, ElectrothermalMapRequest request, NetId measured, NetId reference,
            IReadOnlyList<ThermalConductanceLink> links = null, IReadOnlyList<ThermalSurfaceBoundary> surfaces = null,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (graph == null || primitives == null || values == null || diodes == null || diodes.Count < 1 ||
                specifications == null || specifications.Count != diodes.Count || settings == null || request == null)
                throw new ArgumentException("Operating map requires complete mixed circuit, diode thermal specifications, iteration settings and request.");
            if (measured.IsEmpty || reference.IsEmpty || measured == reference || graph.Net(measured) == null || graph.Net(reference) == null)
                throw new ArgumentException("Operating map needs distinct declared measured/reference nets.");
            cancellation.ThrowIfCancellationRequested();
            var snapshot = ElectrothermalMapSnapshot.Create(graph, primitives, values, diodes, specifications, links, surfaces);
            Preflight(snapshot, request);
            double work = PlannedWork(snapshot.Graph, snapshot.Elements, snapshot.Values, snapshot.Diodes, settings, request);
            var scenarios = new List<ElectrothermalMapScenario>();
            int thermalSolves = 0;
            for (int ai = 0; ai < request.Ambient.Values.Count; ai++)
                for (int bi = 0; bi < request.Bias.Values.Count; bi++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    double ambient = request.Ambient.Values[ai];
                    double biasValue = request.Bias.Values[bi];
                    var elements = ElectrothermalMapCircuit.OverrideSource(snapshot.Elements, request.Source, biasValue, request.Bias.Unit);
                    var scenarioValues = ElectrothermalMapCircuit.OverrideValues(snapshot.Values, request.Source, elements);
                    var physical = PassiveNetwork.Compile(snapshot.Graph, elements, scenarioValues, ambient);
                    var equilibrium = MixedElectrothermalDc.Solve(snapshot.Graph, elements, scenarioValues, snapshot.Diodes,
                        snapshot.Specifications, ambient, settings, cancellation, snapshot.Links, snapshot.Surfaces);
                    if (!equilibrium.EquilibriumResidualMet)
                        throw new ArgumentException("Operating-map thermal equilibrium refused at ambient " + ambient + " degC, bias " + biasValue +
                            ": " + equilibrium.StopReason + ". No partial map published; this is not evidence of physical runaway.");
                    var coldTemperatures = new List<double>();
                    var hotTemperatures = new List<double>();
                    foreach (var node in equilibrium.Nodes)
                        coldTemperatures.Add(node.AmbientKelvin);
                    foreach (var row in equilibrium.FinalRows)
                        hotTemperatures.Add(row.SolvedKelvin);
                    var cold = ElectrothermalMapCircuit.AtTemperatures(physical, snapshot.Diodes, equilibrium.Nodes, coldTemperatures, cancellation);
                    var hot = ElectrothermalMapCircuit.AtTemperatures(physical, snapshot.Diodes, equilibrium.Nodes, hotTemperatures, cancellation);
                    double reproduced = hot.Reproduce(equilibrium);
                    var scenario = new ElectrothermalMapScenario
                    {
                        Index = scenarios.Count,
                        AmbientIndex = ai,
                        BiasIndex = bi,
                        AmbientCelsius = ambient,
                        BiasValue = biasValue,
                        Equilibrium = equilibrium,
                        AmbientBiasResidual = cold.Bias.BiasResidual,
                        HeatedBiasResidual = hot.Bias.BiasResidual,
                        MaximumBiasReproductionError = reproduced,
                        Thermal = Thermal(equilibrium, cold, hot),
                        Responses = Responses(cold, hot, request, measured, reference, cancellation)
                    };
                    scenario.LimitResults = ElectrothermalMapLimits.Evaluate(scenario, request.Limits);
                    scenario.SampledLimitsMet = true;
                    foreach (var limit in scenario.LimitResults)
                    {
                        if (!limit.Defined)
                            scenario.UndefinedLimitCount++;
                        if (!limit.Defined || !limit.Passed)
                            scenario.SampledLimitsMet = false;
                    }
                    thermalSolves += equilibrium.ElectricalSolves;
                    scenarios.Add(scenario);
                }
            var report = new ElectrothermalMapReport
            {
                Request = request,
                Measured = measured,
                Reference = reference,
                Scenarios = scenarios.AsReadOnly(),
                PlannedDenseWork = work,
                ThermalElectricalSolves = thermalSolves,
                AcSolves = 2 * request.ScenarioCount * request.Band.Points
            };
            foreach (var scenario in scenarios)
                if (scenario.UndefinedLimitCount > 0)
                    report.UndefinedScenarioCount++;
                else if (scenario.SampledLimitsMet)
                    report.PassedScenarioCount++;
                else
                    report.FailedScenarioCount++;
            report.Extrema = ElectrothermalMapDiagnostics.Extrema(report, cancellation);
            report.Edges = ElectrothermalMapDiagnostics.Edges(report, cancellation);
            report.Validate(cancellation);
            cancellation.ThrowIfCancellationRequested();
            return report;
        }
    }
}
