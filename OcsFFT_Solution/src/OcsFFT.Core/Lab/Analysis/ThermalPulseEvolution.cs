using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalPowerPulse
    {
        public ComponentInstanceId Component { get; }
        public double Watts { get; }
        public double StartSeconds { get; }
        public double StopSeconds { get; }
        public string Basis { get; }
        public ThermalPowerPulse(ComponentInstanceId component, double watts, double start, double stop, string basis)
        {
            if (component.IsEmpty || !double.IsFinite(watts) || watts <= 0 || watts > 1e6 ||
                !double.IsFinite(start) || !double.IsFinite(stop) || start < 0 || stop <= start ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Thermal pulse needs owner, positive power <=1e6 W, finite ordered nonnegative times and explicit basis.");
            Component = component;
            Watts = watts;
            StartSeconds = start;
            StopSeconds = stop;
            Basis = basis.Trim();
        }
    }
    public sealed class ThermalEvolutionSettings
    {
        public double DurationSeconds { get; }
        public double MaximumStepSeconds { get; }
        public double MinimumStepSeconds { get; }
        public int MaximumElectricalSolves { get; }
        public ThermalEvolutionSettings(double duration, double maximumStep, double minimumStep, int maximumElectricalSolves = 512)
        {
            if (!double.IsFinite(duration) || duration <= 0 || duration > 1e9 || !double.IsFinite(maximumStep) ||
                maximumStep <= 0 || maximumStep > duration || !double.IsFinite(minimumStep) || minimumStep <= 0 ||
                minimumStep > maximumStep || maximumElectricalSolves < 2 || maximumElectricalSolves > 4096)
                throw new ArgumentException("Thermal evolution needs positive finite duration <=1e9 s, ordered minimum/maximum step and 2..4096 electrical solves.");
            if (Math.Ceiling(duration / maximumStep) > 4096)
                throw new ArgumentException("Requested maximum step already requires more than 4096 accepted steps.");
            DurationSeconds = duration;
            MaximumStepSeconds = maximumStep;
            MinimumStepSeconds = minimumStep;
            MaximumElectricalSolves = maximumElectricalSolves;
        }
    }
    public sealed class ThermalEvolutionRow
    {
        public double TimeSeconds { get; internal set; }
        public ComponentInstanceId Component { get; internal set; }
        public double Kelvin { get; internal set; }
        public double ElectricalPowerWatts { get; internal set; }
        public double ExternalHeatWatts { get; internal set; }
        public double ConductedOutWatts { get; internal set; }
        public double SurfaceHeatWatts { get; internal set; }
        public double AmbientHeatWatts { get; internal set; }
        public double StoredEnergyChangeJoules { get; internal set; }
        public double EnergyResidualJoules { get; internal set; }
    }
    public sealed class ThermalEvolutionStep
    {
        public double TimeSeconds { get; internal set; }
        public double StepSeconds { get; internal set; }
        public int ElectricalSolves { get; internal set; }
        public double MaximumTemperatureResidualKelvin { get; internal set; }
        public double MaximumElectricalResidual { get; internal set; }
        public double CumulativeElectricalHeatJoules { get; internal set; }
        public double CumulativeExternalHeatJoules { get; internal set; }
        public double CumulativeAmbientHeatJoules { get; internal set; }
        public double StoredEnergyFromInitialJoules { get; internal set; }
        public double GlobalEnergyResidualJoules { get; internal set; }
    }
    public sealed partial class ThermalPulseEvolutionReport
    {
        public MixedElectrothermalReport InitialEquilibrium { get; internal set; }
        public ThermalPowerPulse Pulse { get; internal set; }
        public ThermalEvolutionSettings Evolution { get; internal set; }
        public DiodeThermalSettings IterationSettings { get; internal set; }
        public IReadOnlyList<ThermalEvolutionRow> Rows { get; internal set; }
        public IReadOnlyList<ThermalEvolutionStep> Steps { get; internal set; }
        public IReadOnlyList<double> CapacitiesJoulesPerKelvin { get; internal set; }
        public IReadOnlyList<DiodeThermalCapacity> DiodeCapacities { get; internal set; }
        public int RejectedAttempts { get; internal set; }
        public int EvolutionElectricalSolves { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
    }
    public static class ThermalPulseEvolution
    {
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
        public static ThermalPulseEvolutionReport Run(CircuitGraph graph, IList<LabElement> primitives,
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
            var initialHeatBalances = equilibrium.FinalHeatBalances();
            var electricalPlan = new MixedThermalElectricalPlan(physical, diodes, equilibrium.Nodes);
            for (int i = 0; i < count; i++)
                rows.Add(new ThermalEvolutionRow { TimeSeconds = 0, Component = equilibrium.Nodes[i].Component, Kelvin = initial[i],
                    ElectricalPowerWatts = equilibrium.FinalRows[i].PowerWatts, ConductedOutWatts = equilibrium.FinalRows[i].ConductedOutWatts,
                    SurfaceHeatWatts = equilibrium.FinalRows[i].SurfaceOutWatts, AmbientHeatWatts = initialHeatBalances[i].HeatToAmbientWatts });
            double time = 0;
            double proposedStep = evolution.MaximumStepSeconds;
            double electricalEnergy = 0;
            double externalEnergy = 0;
            double ambientEnergy = 0;
            int solves = 0;
            int rejected = 0;
            // Scratch arrays are private to this run. On acceptance swap the
            // temperature buffers; on rejection discard by copying the last
            // accepted state over trial. Retained rows contain values only.
            var trial = new double[count];
            var outgoing = new double[count];
            var energyResidual = new double[count];
            var update = new double[count];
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
                Array.Copy(temperature, trial, count);
                List<double> powers = null;
                ThermalConductionSample conduction = null;
                IReadOnlyList<ThermalSurfaceExchange> surfaceExchange = null;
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
                    powers = electricalPlan.Evaluate(trial, cancellation, out residual);
                    solves++;
                    attemptSolves++;
                    maximumElectricalResidual = Math.Max(maximumElectricalResidual, residual);
                    conduction = network.AtTemperatures(trial, 0);
                    surfaceExchange = surfacePlan.AtTemperatures(trial);
                    maximumResidual = 0;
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
                var previousTemperature = temperature;
                temperature = trial;
                trial = previousTemperature;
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
