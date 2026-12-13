// Frozen pre-scratch-reuse implementation; test-only.
using System;
using Enf.OcsFFT.Core.Lab.Solver;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core
{
    internal static class LegacyDiodeThermalEquilibrium
    {
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Diode electrothermal arithmetic exceeds finite support.");
            return value;
        }
        private static DiodeElement AtTemperature(DiodeElement diode, double kelvin)
        {
            var model = diode.Model;
            var updated = new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance,
                kelvin, model.ReferenceTemperatureKelvin);
            double saturation = updated.SaturationCurrentAt(kelvin);
            if (!double.IsFinite(saturation) || saturation <= 0)
                throw new ArgumentException("Generic diode temperature scaling is not numerically supported at requested temperature: " + diode.Owner);
            return new DiodeElement(diode.Owner, diode.Anode, diode.Cathode, updated);
        }
        private static void TemperatureAllowed(double temperature, DiodeThermalSpecification spec)
        {
            if (!double.IsFinite(temperature) || temperature < spec.MinimumKelvin || temperature > spec.MaximumKelvin)
                throw new ArgumentException("Thermal iterate left explicit temperature validity for " + spec.Component + "; this refusal is not proof of physical runaway.");
        }
        private static List<DiodeThermalSpecification> Match(IList<DiodeElement> diodes,
            IReadOnlyList<DiodeThermalSpecification> specifications, double ambient)
        {
            if (diodes == null || diodes.Count == 0 || diodes.Count > 64 || specifications == null || specifications.Count != diodes.Count)
                throw new ArgumentException("Electrothermal DC requires 1..64 diodes and exactly one explicit thermal specification per diode.");
            var map = new Dictionary<ComponentInstanceId, DiodeThermalSpecification>();
            foreach (var spec in specifications)
            {
                if (spec == null || map.ContainsKey(spec.Component))
                    throw new ArgumentException("Null or duplicate thermal specification identity.");
                TemperatureAllowed(ambient, spec);
                map.Add(spec.Component, spec);
            }
            var owners = new HashSet<ComponentInstanceId>();
            var ordered = new List<DiodeThermalSpecification>();
            foreach (var diode in diodes)
            {
                DiodeThermalSpecification spec;
                if (diode == null || !owners.Add(diode.Owner) || !map.TryGetValue(diode.Owner, out spec))
                    throw new ArgumentException("Null/duplicate diode or unmatched thermal specification.");
                ordered.Add(spec);
            }
            return ordered;
        }
        public static DiodeThermalEquilibriumReport Solve(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications,
            double ambientCelsius, DiodeThermalSettings settings,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (graph == null || primitives == null || values == null || settings == null)
                throw new ArgumentException("Electrothermal DC needs a circuit, values and bounded solver settings.");
            double ambient = Finite(ambientCelsius + 273.15);
            var ordered = Match(diodes, specifications, ambient);
            cancellation.ThrowIfCancellationRequested();
            var snapshot = new CircuitGraph();
            foreach (var net in graph.Nets)
                snapshot.AddNet(net.Id, net.IsGround);
            var physical = PassiveNetwork.Compile(snapshot, new List<LabElement>(primitives), values, ambientCelsius);
            if (physical.ThermalBindings.Count > 0)
                throw new ArgumentException("Diode-only equilibrium refuses configured resistor thermal feedback; coupled resistor/diode heating is not silently ignored.");
            int branches = 0;
            foreach (var element in physical.Elements)
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches++;
            double order = Math.Max(1, physical.Graph.Nets.Count + branches);
            double work = settings.MaximumIterations * 100.0 * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole-electrothermal-schedule DC dense/bias work budget exceeded.");
            var original = new List<DiodeElement>(diodes);
            var temperatures = new double[original.Count];
            for (int i = 0; i < temperatures.Length; i++)
                temperatures[i] = ambient;
            var history = new List<DiodeThermalIteration>();
            var finalRows = new List<DiodeThermalIteration>();
            bool met = false;
            int solves = 0;
            for (int iteration = 0; iteration < settings.MaximumIterations; iteration++)
            {
                cancellation.ThrowIfCancellationRequested();
                var current = new List<DiodeElement>();
                for (int i = 0; i < original.Count; i++)
                {
                    TemperatureAllowed(temperatures[i], ordered[i]);
                    current.Add(AtTemperature(original[i], temperatures[i]));
                }
                var linear = BiasedAcCircuit.Create(physical.Graph, physical.Elements, current, physical.StorageBindings, true);
                solves++;
                var readbacks = new Dictionary<ComponentInstanceId, DiodeBiasReadback>();
                foreach (var row in linear.Diodes)
                    readbacks.Add(row.Component, row);
                finalRows = new List<DiodeThermalIteration>();
                met = true;
                double totalDiodePower = 0;
                for (int i = 0; i < current.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var diode = current[i];
                    var bias = readbacks[diode.Owner];
                    double junction = Finite(bias.Voltage - bias.Current * (diode.Model.SeriesResistance?.Typ ?? 0));
                    diode.Model.CheckValidity(junction);
                    if (diode.Model.CriticalVoltage <= 0 || junction > diode.Model.CriticalVoltage)
                        throw new ArgumentException("Electrothermal physical interpretation refuses diode numerical critical-voltage continuation: " + diode.Owner);
                    double power = Finite(bias.Voltage * bias.Current);
                    if (power < 0)
                        throw new ArgumentException("Negative diode terminal dissipation is outside this non-photoactive heating model.");
                    totalDiodePower = Finite(totalDiodePower + power);
                    double target = Finite(ambient + ordered[i].KelvinPerWatt * power);
                    double residual = Finite(target - temperatures[i]);
                    met &= Math.Abs(residual) <= settings.ResidualToleranceKelvin;
                    var row = new DiodeThermalIteration
                    {
                        Iteration = iteration, Component = diode.Owner, SolvedKelvin = temperatures[i],
                        TargetKelvin = target, TemperatureResidualKelvin = residual,
                        TerminalVoltage = bias.Voltage, TerminalCurrent = bias.Current, TerminalConductance = bias.Conductance,
                        DissipatedWatts = power, ElectricalResidual = linear.BiasResidual
                    };
                    history.Add(row);
                    finalRows.Add(row);
                }
                if (met || iteration == settings.MaximumIterations - 1)
                    break;
                for (int i = 0; i < temperatures.Length; i++)
                {
                    double proposed = settings.Relaxation * finalRows[i].TemperatureResidualKelvin;
                    double limited = Math.Max(-settings.MaximumStepKelvin, Math.Min(settings.MaximumStepKelvin, proposed));
                    double next = Finite(temperatures[i] + limited);
                    TemperatureAllowed(next, ordered[i]);
                    if (next == temperatures[i] && Math.Abs(finalRows[i].TemperatureResidualKelvin) > settings.ResidualToleranceKelvin)
                        throw new ArgumentException("Thermal update is numerically indistinct before residual tolerance is met.");
                    temperatures[i] = next;
                }
            }
            cancellation.ThrowIfCancellationRequested();
            return new DiodeThermalEquilibriumReport
            {
                AmbientKelvin = ambient, Settings = settings, Specifications = ordered.AsReadOnly(),
                History = history.AsReadOnly(), FinalRows = finalRows.AsReadOnly(), EquilibriumResidualMet = met,
                ElectricalSolves = solves, PlannedDenseWork = work,
                StopReason = met ? "All actual thermal residuals met at the last electrically solved temperatures."
                    : "Maximum iterations exhausted; NO equilibrium result accepted. Last solved iterates retained as diagnostics only."
            };
        }
    }
}
