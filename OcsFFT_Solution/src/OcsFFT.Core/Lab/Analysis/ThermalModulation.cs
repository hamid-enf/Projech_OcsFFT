using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ThermalModulation
    {
        private static double Work(ElectrothermalMapSnapshot snapshot, double ambient, DiodeThermalSettings settings,
            ThermalModulationRequest request)
        {
            var physical = PassiveNetwork.Compile(snapshot.Graph, snapshot.Elements, snapshot.Values, ambient);
            int nodes = physical.ThermalBindings.Count + snapshot.Diodes.Count;
            if (nodes > 16 || nodes < 2)
                throw new ArgumentException("Thermal modulation supports 2..16 configured mixed thermal nodes including fixed sinks.");
            int branches = 0;
            foreach (var element in physical.Elements)
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches++;
            double order = Math.Max(1, physical.Graph.Nets.Count + branches + 2 * snapshot.Diodes.Count);
            double electrical = (settings.MaximumIterations + 2.0 + 8 * nodes) * 100 * order * order * order;
            double thermal = 4.0 * request.Points * (Math.Pow(2 * nodes, 3) + (nodes + 1.0) * Math.Pow(2 * nodes, 2));
            double total = electrical + thermal;
            if (!double.IsFinite(total) || total > 2e8)
                throw new ArgumentException("Whole equilibrium/local-power/observable/harmonic schedule exceeds shared 2e8 dense-work budget.");
            return total;
        }
        private static void Preflight(ElectrothermalMapSnapshot snapshot, double ambient, ThermalModulationRequest request,
            IReadOnlyList<DiodeThermalCapacity> capacities)
        {
            var physical = PassiveNetwork.Compile(snapshot.Graph, snapshot.Elements, snapshot.Values, ambient);
            var dynamicOwners = new HashSet<ComponentInstanceId>();
            foreach (var binding in physical.ThermalBindings)
                if (binding.Model.Resistance.Typ > 0)
                    dynamicOwners.Add(binding.Owner);
            foreach (var spec in snapshot.Specifications)
                if (spec.KelvinPerWatt > 0)
                    dynamicOwners.Add(spec.Component);
            foreach (var drive in request.Drives)
                if (!dynamicOwners.Contains(drive.Owner))
                    throw new ArgumentException("Heat request names an absent/fixed thermal owner before any equilibrium solve: " + drive.Owner);
            if (dynamicOwners.Count == 0)
                throw new ArgumentException("Thermal modulation requires at least one dynamic heat capacity.");
            var diodeOwners = new HashSet<ComponentInstanceId>();
            foreach (var diode in snapshot.Diodes)
                diodeOwners.Add(diode.Owner);
            var supplied = new HashSet<ComponentInstanceId>();
            foreach (var capacity in capacities)
            {
                if (capacity == null || !diodeOwners.Contains(capacity.Component) || !supplied.Add(capacity.Component))
                    throw new ArgumentException("Thermal modulation has absent/duplicate/null diode capacity owner.");
            }
            if (supplied.Count != diodeOwners.Count)
                throw new ArgumentException("Thermal modulation needs an explicit capacity per diode, including fixed-sink declarations.");
            long retained = (long)dynamicOwners.Count * dynamicOwners.Count * request.Points;
            if (retained > 65536)
                throw new ArgumentException("Thermal modulation exceeds 65536 retained complex unit-heat response cells.");
        }
        internal static IReadOnlyList<ThermalImpedanceExtremum> Extrema(MixedThermalLinearizationReport local,
            IReadOnlyList<ThermalModulationPoint> points, CancellationToken token)
        {
            var result = new List<ThermalImpedanceExtremum>();
            for (int row = 0; row < local.States.Count; row++)
                for (int col = 0; col < local.States.Count; col++)
                {
                    token.ThrowIfCancellationRequested();
                    var maximum = new ThermalImpedanceExtremum
                    {
                        Observed = local.States[row].Component,
                        Driven = local.States[col].Component
                    };
                    bool first = true;
                    foreach (var point in points)
                    {
                        var value = point.ImpedanceKelvinPerWatt[row, col];
                        if (first || value.Magnitude > maximum.MaximumMagnitudeKelvinPerWatt)
                        {
                            maximum.MaximumMagnitudeKelvinPerWatt = value.Magnitude;
                            maximum.FrequencyHz = point.FrequencyHz;
                            maximum.PhaseDegrees = Math.Atan2(value.Imaginary, value.Real) * 180 / Math.PI;
                        }
                        first = false;
                    }
                    result.Add(maximum);
                }
            return result.AsReadOnly();
        }
        public static ThermalModulationReport Run(CircuitGraph graph, IList<LabElement> primitives, ValueMap values,
            IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications,
            IReadOnlyList<DiodeThermalCapacity> capacities, double ambientCelsius, DiodeThermalSettings settings,
            ThermalModulationRequest request, NetId measured, NetId reference,
            IReadOnlyList<ThermalConductanceLink> links = null, IReadOnlyList<ThermalSurfaceBoundary> surfaces = null,
            double derivativeStepKelvin = .001, CancellationToken cancellation = default(CancellationToken))
        {
            if (graph == null || primitives == null || values == null || diodes == null || specifications == null ||
                settings == null || request == null || capacities == null)
                throw new ArgumentException("Thermal modulation requires complete mixed circuit, capacities, numerical settings and explicit harmonic request.");
            if (measured.IsEmpty || reference.IsEmpty || measured == reference || graph.Net(measured) == null || graph.Net(reference) == null)
                throw new ArgumentException("Thermal modulation observation requires distinct declared measured/reference nets.");
            cancellation.ThrowIfCancellationRequested();
            var snapshot = ElectrothermalMapSnapshot.Create(graph, primitives, values, diodes, specifications, links, surfaces);
            Preflight(snapshot, ambientCelsius, request, capacities);
            double work = Work(snapshot, ambientCelsius, settings, request);
            var local = MixedThermalLinearization.Run(snapshot.Graph, snapshot.Elements, snapshot.Values, snapshot.Diodes,
                snapshot.Specifications, capacities, ambientCelsius, settings, snapshot.Links, derivativeStepKelvin, cancellation, snapshot.Surfaces);
            if (!local.DerivativeAgreementMet)
                throw new ArgumentException("Common h/h2 power derivatives failed agreement; harmonic thermal response not published.");
            if (local.States.Count == 0)
                throw new ArgumentException("No dynamic thermal states: all configured owners are fixed-temperature sinks.");
            bool decay = true;
            var states = new HashSet<ComponentInstanceId>();
            foreach (var state in local.States)
            {
                states.Add(state.Component);
                decay &= state.GershgorinUpperPerSecond < -1e-9;
            }
            foreach (var drive in request.Drives)
                if (!states.Contains(drive.Owner))
                    throw new ArgumentException("Harmonic heat drive must name a dynamic thermal owner, not an absent/fixed-temperature owner: " + drive.Owner);
            if (request.RequireComputedDecay && !decay)
                throw new ArgumentException("Sufficient computed decay condition not met; use explicit formal-response policy only if you accept no attracting periodic-state claim.");
            var physical = PassiveNetwork.Compile(snapshot.Graph, snapshot.Elements, snapshot.Values, ambientCelsius);
            var derivatives = ThermalObservableLinearization.Run(physical, snapshot.Diodes, local, measured, reference, cancellation);
            if (!derivatives.AgreementMet)
                throw new ArgumentException("Observable h/h2 derivative agreement failed; no thermal-to-electrical readback published.");
            int n = local.States.Count;
            var stiffness = new double[n, n];
            for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                    stiffness[row, col] = ElectrothermalMapCircuit.Finite(-local.States[row].CapacityJoulesPerKelvin *
                        local.DynamicMatrixPerSecond[row, col], "thermal modulation stiffness");
            var points = new List<ThermalModulationPoint>(request.Points);
            var balancePlan = new ThermalModulationBalance.Plan(local, request);
            bool excursions = true;
            foreach (double frequency in request.Frequencies())
            {
                cancellation.ThrowIfCancellationRequested();
                var point = ThermalModulationBalance.Point(balancePlan, derivatives, stiffness, frequency, cancellation);
                excursions &= point.ExcursionChecksMet;
                points.Add(point);
            }
            var report = new ThermalModulationReport
            {
                Linearization = local,
                Request = request,
                Derivatives = derivatives,
                Measured = measured,
                Reference = reference,
                StiffnessWattsPerKelvin = stiffness,
                Points = points.AsReadOnly(),
                ImpedanceExtrema = Extrema(local, points, cancellation),
                PlannedDenseWork = work,
                ObservableElectricalSolves = derivatives.Trials.Count,
                SufficientComputedDecayMet = decay,
                AllExcursionChecksMet = excursions
            };
            report.Validate(cancellation);
            cancellation.ThrowIfCancellationRequested();
            return report;
        }
    }
}
