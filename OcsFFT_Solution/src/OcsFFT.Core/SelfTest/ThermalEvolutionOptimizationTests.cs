using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ThermalEvolutionOptimizationTests
    {
        internal static void Compare(ThermalPulseEvolutionReport actual, ThermalPulseEvolutionReport expected)
        {
            bool same = actual.Rows.Count == expected.Rows.Count && actual.Steps.Count == expected.Steps.Count &&
                actual.RejectedAttempts == expected.RejectedAttempts && actual.EvolutionElectricalSolves == expected.EvolutionElectricalSolves;
            for (int i = 0; same && i < actual.Rows.Count; i++)
            {
                var a = actual.Rows[i]; var b = expected.Rows[i];
                same &= a.TimeSeconds == b.TimeSeconds && a.Component == b.Component && a.Kelvin == b.Kelvin &&
                    a.ElectricalPowerWatts == b.ElectricalPowerWatts && a.ExternalHeatWatts == b.ExternalHeatWatts &&
                    a.ConductedOutWatts == b.ConductedOutWatts && a.SurfaceHeatWatts == b.SurfaceHeatWatts &&
                    a.AmbientHeatWatts == b.AmbientHeatWatts && a.StoredEnergyChangeJoules == b.StoredEnergyChangeJoules &&
                    a.EnergyResidualJoules == b.EnergyResidualJoules;
            }
            for (int i = 0; same && i < actual.Steps.Count; i++)
            {
                var a = actual.Steps[i]; var b = expected.Steps[i];
                same &= a.TimeSeconds == b.TimeSeconds && a.StepSeconds == b.StepSeconds && a.ElectricalSolves == b.ElectricalSolves &&
                    a.MaximumTemperatureResidualKelvin == b.MaximumTemperatureResidualKelvin &&
                    a.MaximumElectricalResidual == b.MaximumElectricalResidual &&
                    a.CumulativeElectricalHeatJoules == b.CumulativeElectricalHeatJoules &&
                    a.CumulativeExternalHeatJoules == b.CumulativeExternalHeatJoules &&
                    a.CumulativeAmbientHeatJoules == b.CumulativeAmbientHeatJoules &&
                    a.StoredEnergyFromInitialJoules == b.StoredEnergyFromInitialJoules && a.GlobalEnergyResidualJoules == b.GlobalEnergyResidualJoules;
            }
            SelfTestHost.Check(same, "thermal evolution reusable scratch: complete retained trajectory, solve/rejection counts and energy ledger match pre-reuse reference");
        }
        // Frozen pre-scratch implementation: private oracle, never production.
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Thermal evolution exceeds finite arithmetic.");
            return value;
        }
        private static double NextBoundary(double time, ThermalPowerPulse pulse, double duration)
        {
            if (time < pulse.StartSeconds)
                return Math.Min(pulse.StartSeconds, duration);
            if (time < pulse.StopSeconds)
                return Math.Min(pulse.StopSeconds, duration);
            return duration;
        }
        internal static ThermalPulseEvolutionReport LegacyRun(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specs,
            IReadOnlyList<DiodeThermalCapacity> diodeCapacities, IReadOnlyList<ThermalConductanceLink> links,
            double ambientCelsius, DiodeThermalSettings iteration, ThermalEvolutionSettings evolution,
            ThermalPowerPulse pulse, CancellationToken cancellation = default(CancellationToken),
            IReadOnlyList<ThermalSurfaceBoundary> surfaceBoundaries = null)
        {
            if (graph == null || primitives == null || values == null || diodes == null || diodeCapacities == null ||
                iteration == null || evolution == null || pulse == null || pulse.StopSeconds > evolution.DurationSeconds || diodeCapacities.Count != diodes.Count)
                throw new ArgumentException("Thermal pulse evolution requires circuit/models, capacities, bounded settings and a pulse within duration.");
            cancellation.ThrowIfCancellationRequested();
            var physical = PassiveNetwork.Compile(graph, new List<LabElement>(primitives), values, ambientCelsius);
            if (physical.ThermalBindings.Count + diodes.Count > 16)
                throw new ArgumentException("Quasi-static thermal evolution supports at most 16 configured thermal nodes.");
            int branches = 0;
            foreach (var e in physical.Elements)
                if (e.Kind == ElementKind.VoltageSource || e.Kind == ElementKind.Inductor)
                    branches++;
            double order = Math.Max(1, physical.Graph.Nets.Count + branches);
            double work = (iteration.MaximumIterations + (double)evolution.MaximumElectricalSolves) * 100 * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole initial-equilibrium plus evolution DC work schedule exceeds shared dense/bias budget.");
            var capacitiesByOwner = new Dictionary<ComponentInstanceId, DiodeThermalCapacity>();
            foreach (var capacity in diodeCapacities)
            {
                if (capacity == null || capacitiesByOwner.ContainsKey(capacity.Component))
                    throw new ArgumentException("Null/duplicate evolution heat capacity owner.");
                capacitiesByOwner.Add(capacity.Component, capacity);
            }
            foreach (var diode in diodes)
                if (diode == null || !capacitiesByOwner.ContainsKey(diode.Owner))
                    throw new ArgumentException("Unmatched evolution diode heat capacity.");
            var equilibrium = MixedElectrothermalDc.Solve(graph, primitives, values, diodes, specs, ambientCelsius, iteration, cancellation, links, surfaceBoundaries);
            if (!equilibrium.EquilibriumResidualMet)
                throw new ArgumentException("Thermal evolution requires accepted initial mixed equilibrium; no diagnostic iterate is used as initial state.");
            int count = equilibrium.Nodes.Count;
            var initial = new double[count];
            var temperature = new double[count];
            var capacities = new double[count];
            int pulseIndex = -1;
            for (int i = 0; i < count; i++)
            {
                var node = equilibrium.Nodes[i];
                initial[i] = temperature[i] = equilibrium.FinalRows[i].SolvedKelvin;
                capacities[i] = node.Kind == "diode" ? capacitiesByOwner[node.Component].JoulesPerKelvin : node.CapacityJoulesPerKelvin ?? 0;
                if (!double.IsFinite(capacities[i]) || capacities[i] <= 0)
                    throw new ArgumentException("Thermal evolution needs finite positive heat capacity per node.");
                if (node.Component == pulse.Component)
                    pulseIndex = i;
            }
            if (pulseIndex < 0)
                throw new ArgumentException("Pulse owner is not a configured thermal node.");
            var network = new ThermalConductanceNetwork(equilibrium.Nodes, equilibrium.ThermalLinks);
            var laplacian = network.ConductanceLaplacian();
            var surfacePlan = new ThermalSurfacePlan(equilibrium.Nodes, equilibrium.SurfaceBoundaries);
            var rows = new List<ThermalEvolutionRow>();
            var steps = new List<ThermalEvolutionStep>();
            for (int i = 0; i < count; i++)
                rows.Add(new ThermalEvolutionRow { TimeSeconds = 0, Component = equilibrium.Nodes[i].Component, Kelvin = initial[i],
                    ElectricalPowerWatts = equilibrium.FinalRows[i].PowerWatts, ConductedOutWatts = equilibrium.FinalRows[i].ConductedOutWatts,
                    SurfaceHeatWatts = equilibrium.FinalRows[i].SurfaceOutWatts, AmbientHeatWatts = equilibrium.FinalHeatBalances()[i].HeatToAmbientWatts });
            double time = 0;
            double proposedStep = evolution.MaximumStepSeconds;
            double electricalEnergy = 0;
            double externalEnergy = 0;
            double ambientEnergy = 0;
            int solves = 0;
            int rejected = 0;
            while (time < evolution.DurationSeconds)
            {
                cancellation.ThrowIfCancellationRequested();
                if (steps.Count >= 4096)
                    throw new ArgumentException("Thermal evolution accepted-step cap exceeded; no partial trajectory published.");
                double boundary = NextBoundary(time, pulse, evolution.DurationSeconds);
                double nextTime = Math.Min(boundary, time + proposedStep);
                double h = nextTime - time;
                if (!double.IsFinite(h) || h <= 0 || nextTime == time)
                    throw new ArgumentException("Thermal evolution time increment is numerically indistinct.");
                bool pulseActive = time >= pulse.StartSeconds && time < pulse.StopSeconds;
                double applied = pulseActive ? pulse.Watts : 0;
                var trial = (double[])temperature.Clone();
                List<double> powers = null;
                ThermalConductionSample conduction = null;
                IReadOnlyList<ThermalSurfaceExchange> surfaceExchange = null;
                var outgoing = new double[count];
                var energyResidual = new double[count];
                bool accepted = false;
                int attemptSolves = 0;
                double maximumResidual = 0;
                double maximumElectricalResidual = 0;
                for (int it = 0; it < iteration.MaximumIterations; it++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (solves >= evolution.MaximumElectricalSolves)
                        throw new ArgumentException("Evolution electrical-solve budget exhausted; no partial trajectory published.");
                    double residual;
                    powers = MixedThermalLinearization.Evaluate(physical, diodes, equilibrium.Nodes, trial, cancellation, out residual);
                    solves++;
                    attemptSolves++;
                    maximumElectricalResidual = Math.Max(maximumElectricalResidual, residual);
                    conduction = network.AtTemperatures(trial, 0);
                    surfaceExchange = surfacePlan.AtTemperatures(trial);
                    maximumResidual = 0;
                    var update = new double[count];
                    for (int i = 0; i < count; i++)
                    {
                        var node = equilibrium.Nodes[i];
                        double external = i == pulseIndex ? applied : 0;
                        double generated = Finite(powers[i] + external - conduction.NetOutwardWatts[i]);
                        if (node.ThetaKelvinPerWatt == 0)
                        {
                            outgoing[i] = generated;
                            energyResidual[i] = 0;
                            continue;
                        }
                        outgoing[i] = Finite((trial[i] - node.AmbientKelvin) / node.ThetaKelvinPerWatt + surfaceExchange[i].OutwardWatts);
                        double stored = Finite(capacities[i] * (trial[i] - temperature[i]));
                        energyResidual[i] = Finite(stored - h * (generated - outgoing[i]));
                        // Residual in K is the actual backward-Euler heat equation divided by C.
                        double temperatureResidual = Finite(energyResidual[i] / capacities[i]);
                        maximumResidual = Math.Max(maximumResidual, Math.Abs(temperatureResidual));
                        double diagonal = Finite(capacities[i] / h + 1 / node.ThetaKelvinPerWatt + laplacian[i, i] + surfaceExchange[i].DerivativeWattsPerKelvin);
                        update[i] = Finite(-iteration.Relaxation * (energyResidual[i] / h) / diagonal);
                    }
                    if (maximumResidual <= iteration.ResidualToleranceKelvin)
                    {
                        accepted = true;
                        break;
                    }
                    bool inside = true;
                    for (int i = 0; i < count; i++)
                    {
                        double delta = Math.Max(-iteration.MaximumStepKelvin, Math.Min(iteration.MaximumStepKelvin, update[i]));
                        double next = Finite(trial[i] + delta);
                        var node = equilibrium.Nodes[i];
                        inside &= next >= node.MinimumKelvin && next <= node.MaximumKelvin;
                        trial[i] = next;
                    }
                    if (!inside)
                        break;
                }
                if (!accepted)
                {
                    rejected++;
                    if (h / 2 < evolution.MinimumStepSeconds)
                        throw new ArgumentException("Thermal step failed before minimum timestep; no partial trajectory published.");
                    proposedStep = h / 2;
                    continue;
                }
                double storedTotal = 0;
                for (int i = 0; i < count; i++)
                {
                    double external = i == pulseIndex ? applied : 0;
                    double stored = equilibrium.Nodes[i].ThetaKelvinPerWatt == 0 ? 0 : Finite(capacities[i] * (trial[i] - temperature[i]));
                    electricalEnergy = Finite(electricalEnergy + h * powers[i]);
                    externalEnergy = Finite(externalEnergy + h * external);
                    ambientEnergy = Finite(ambientEnergy + h * outgoing[i]);
                    if (equilibrium.Nodes[i].ThetaKelvinPerWatt > 0)
                        storedTotal = Finite(storedTotal + capacities[i] * (trial[i] - initial[i]));
                    rows.Add(new ThermalEvolutionRow
                    {
                        TimeSeconds = nextTime, Component = equilibrium.Nodes[i].Component, Kelvin = trial[i], ElectricalPowerWatts = powers[i],
                        ExternalHeatWatts = external, SurfaceHeatWatts = surfaceExchange[i].OutwardWatts, ConductedOutWatts = conduction.NetOutwardWatts[i], AmbientHeatWatts = outgoing[i],
                        StoredEnergyChangeJoules = stored, EnergyResidualJoules = energyResidual[i]
                    });
                }
                steps.Add(new ThermalEvolutionStep
                {
                    TimeSeconds = nextTime, StepSeconds = h, ElectricalSolves = attemptSolves, MaximumTemperatureResidualKelvin = maximumResidual,
                    MaximumElectricalResidual = maximumElectricalResidual, CumulativeElectricalHeatJoules = electricalEnergy,
                    CumulativeExternalHeatJoules = externalEnergy, CumulativeAmbientHeatJoules = ambientEnergy,
                    StoredEnergyFromInitialJoules = storedTotal, GlobalEnergyResidualJoules = Finite(storedTotal - electricalEnergy - externalEnergy + ambientEnergy)
                });
                temperature = trial;
                time = nextTime;
                proposedStep = Math.Min(evolution.MaximumStepSeconds, h * 2);
            }
            cancellation.ThrowIfCancellationRequested();
            var report = new ThermalPulseEvolutionReport
            {
                InitialEquilibrium = equilibrium, Pulse = pulse, Evolution = evolution, IterationSettings = iteration,
                Rows = rows.AsReadOnly(), Steps = steps.AsReadOnly(), CapacitiesJoulesPerKelvin = new List<double>(capacities).AsReadOnly(),
                DiodeCapacities = new List<DiodeThermalCapacity>(diodeCapacities).AsReadOnly(), RejectedAttempts = rejected,
                EvolutionElectricalSolves = solves, PlannedDenseWork = work
            };
            report.AuditEnergyLedger();
            report.AuditTrajectorySurfaces(cancellation);
            return report;
        }
    }
}
