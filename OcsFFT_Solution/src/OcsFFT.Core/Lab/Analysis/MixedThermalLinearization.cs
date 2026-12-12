using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeThermalCapacity
    {
        public ComponentInstanceId Component { get; }
        public double JoulesPerKelvin { get; }
        public string Basis { get; }
        public DiodeThermalCapacity(ComponentInstanceId component, double capacity, string basis)
        {
            if (component.IsEmpty || !double.IsFinite(capacity) || capacity < 1e-12 || capacity > 1e12 ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Diode heat capacity needs explicit owner, 1e-12..1e12 J/K and attributed basis.");
            Component = component;
            JoulesPerKelvin = capacity;
            Basis = basis.Trim();
        }
    }
    public sealed class ThermalDerivativeTrial
    {
        public int Column { get; internal set; }
        public double OffsetKelvin { get; internal set; }
        public double ElectricalResidual { get; internal set; }
        public IReadOnlyList<double> PowersWatts { get; internal set; }
    }
    public sealed class ThermalDynamicState
    {
        public ComponentInstanceId Component { get; internal set; }
        public double TemperatureKelvin { get; internal set; }
        public double CapacityJoulesPerKelvin { get; internal set; }
        public string CapacityBasis { get; internal set; }
        public double GershgorinLowerPerSecond { get; internal set; }
        public double GershgorinUpperPerSecond { get; internal set; }
        public double PerturbationKelvin { get; internal set; }
        public string DifferenceScheme { get; internal set; }
    }
    public sealed partial class MixedThermalLinearizationReport
    {
        public MixedElectrothermalReport Equilibrium { get; internal set; }
        public IReadOnlyList<ThermalDynamicState> States { get; internal set; }
        public IReadOnlyList<ComponentInstanceId> FixedTemperatureOwners { get; internal set; }
        public IReadOnlyList<ThermalDerivativeTrial> Trials { get; internal set; }
        public double[,] PowerJacobianWattsPerKelvin { get; internal set; }
        public double[,] DynamicMatrixPerSecond { get; internal set; }
        public double MaximumDerivativeDisagreement { get; internal set; }
        public bool DerivativeAgreementMet { get; internal set; }
        public string Classification { get; internal set; }
        public double TracePerSecond { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
        public ThermalStaticSusceptibility StaticSusceptibility { get; internal set; }
        public IReadOnlyList<DiodeThermalCapacity> CapacitySpecifications { get; internal set; }
    }
    public static class MixedThermalLinearization
    {
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Local thermal linearization exceeds finite arithmetic.");
            return value;
        }
        internal static List<double> Evaluate(PassiveNetwork physical, IList<DiodeElement> original,
            IReadOnlyList<MixedThermalNode> nodes, double[] temperature, CancellationToken token, out double residual)
        {
            token.ThrowIfCancellationRequested();
            var elements = new List<LabElement>(physical.Elements);
            var index = new Dictionary<ComponentInstanceId, int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (temperature[i] < nodes[i].MinimumKelvin || temperature[i] > nodes[i].MaximumKelvin)
                    throw new ArgumentException("Thermal derivative perturbation left explicit validity interval.");
                index.Add(nodes[i].Component, i);
            }
            var primitiveIndex = new Dictionary<ComponentInstanceId, int>(elements.Count);
            for (int i = 0; i < elements.Count; i++)
                if (!primitiveIndex.TryAdd(elements[i].Owner, i))
                    throw new ArgumentException("Duplicate local thermal primitive.");
            foreach (var binding in physical.ThermalBindings)
            {
                int position;
                if (!primitiveIndex.TryGetValue(binding.Primitive, out position))
                    throw new ArgumentException("Missing local thermal resistor primitive.");
                var e = elements[position];
                elements[position] = new LabElement(e.Owner, e.Kind, e.NetA, e.NetB,
                    binding.AtTemperature(temperature[index[binding.Owner]] - 273.15));
            }
            var diodes = new List<DiodeElement>();
            foreach (var diode in original)
            {
                var model = diode.Model;
                diodes.Add(new DiodeElement(diode.Owner, diode.Anode, diode.Cathode,
                    new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance,
                        temperature[index[diode.Owner]], model.ReferenceTemperatureKelvin)));
            }
            var solved = BiasedAcCircuit.Create(physical.Graph, elements, diodes, physical.StorageBindings, true);
            residual = solved.BiasResidual;
            var powers = new double[nodes.Count];
            foreach (var binding in physical.ThermalBindings)
            {
                var element = elements[primitiveIndex[binding.Primitive]];
                double voltage = TransientSolver.ElementVoltage(solved.OperatingPoint.System, solved.OperatingPoint.X, element);
                powers[index[binding.Owner]] = Finite(voltage * (voltage / element.Primary.Typ));
            }
            var models = new Dictionary<ComponentInstanceId, DiodeElement>();
            foreach (var diode in diodes)
                models.Add(diode.Owner, diode);
            foreach (var bias in solved.Diodes)
            {
                var diode = models[bias.Component];
                double junction = Finite(bias.Voltage - bias.Current * (diode.Model.SeriesResistance?.Typ ?? 0));
                diode.Model.CheckValidity(junction);
                if (diode.Model.CriticalVoltage <= 0 || junction > diode.Model.CriticalVoltage)
                    throw new ArgumentException("Thermal derivative refuses diode numerical vcrit continuation.");
                powers[index[bias.Component]] = Finite(bias.Voltage * bias.Current);
            }
            foreach (double power in powers)
                if (power < 0)
                    throw new ArgumentException("Thermal derivative does not model negative/photoactive dissipation.");
            token.ThrowIfCancellationRequested();
            return new List<double>(powers);
        }
        private static IReadOnlyList<double> Trial(PassiveNetwork physical, IList<DiodeElement> diodes,
            MixedElectrothermalReport equilibrium, double[] temperatures, int nodeIndex, int column, double offset,
            List<ThermalDerivativeTrial> trials, CancellationToken token)
        {
            var shifted = (double[])temperatures.Clone();
            shifted[nodeIndex] = Finite(shifted[nodeIndex] + offset);
            if (offset != 0 && shifted[nodeIndex] == temperatures[nodeIndex])
                throw new ArgumentException("Thermal derivative step is numerically indistinct.");
            double residual;
            var powers = Evaluate(physical, diodes, equilibrium.Nodes, shifted, token, out residual).AsReadOnly();
            trials.Add(new ThermalDerivativeTrial { Column = column, OffsetKelvin = offset, ElectricalResidual = residual, PowersWatts = powers });
            return powers;
        }
        public static MixedThermalLinearizationReport Run(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications,
            IReadOnlyList<DiodeThermalCapacity> capacities, double ambientCelsius, DiodeThermalSettings settings,
            IReadOnlyList<ThermalConductanceLink> links, double perturbationKelvin = .001,
            CancellationToken cancellation = default(CancellationToken), IReadOnlyList<ThermalSurfaceBoundary> surfaceBoundaries = null)
        {
            if (graph == null || primitives == null || values == null || diodes == null || settings == null || capacities == null ||
                capacities.Count != diodes.Count || !double.IsFinite(perturbationKelvin) || perturbationKelvin < 1e-6 || perturbationKelvin > 1)
                throw new ArgumentException("Thermal linearization needs a circuit, capacity per diode and perturbation 1e-6..1 K.");
            cancellation.ThrowIfCancellationRequested();
            var physical = PassiveNetwork.Compile(graph, new List<LabElement>(primitives), values, ambientCelsius);
            int maximumStates = physical.ThermalBindings.Count + diodes.Count;
            if (maximumStates > 16)
                throw new ArgumentException("Local thermal derivative audit supports at most 16 total configured thermal nodes.");
            int branches = 0;
            foreach (var e in physical.Elements)
                if (e.Kind == ElementKind.VoltageSource || e.Kind == ElementKind.Inductor)
                    branches++;
            double order = Math.Max(1, physical.Graph.Nets.Count + branches);
            double work = (settings.MaximumIterations + 1.0 + 4 * maximumStates) * 100 * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole equilibrium-plus-local-derivatives dense/bias budget exceeded.");
            var cap = new Dictionary<ComponentInstanceId, DiodeThermalCapacity>();
            foreach (var capacity in capacities)
            {
                if (capacity == null || cap.ContainsKey(capacity.Component))
                    throw new ArgumentException("Null/duplicate diode heat-capacity identity.");
                cap.Add(capacity.Component, capacity);
            }
            foreach (var diode in diodes)
                if (diode == null || !cap.ContainsKey(diode.Owner))
                    throw new ArgumentException("Unmatched diode heat-capacity identity.");
            var equilibrium = MixedElectrothermalDc.Solve(graph, primitives, values, diodes, specifications,
                ambientCelsius, settings, cancellation, links, surfaceBoundaries);
            if (!equilibrium.EquilibriumResidualMet)
                throw new ArgumentException("Local dynamics requires residual-accepted equilibrium; inspect mixed thermal diagnostics first.");
            var temperatures = new double[equilibrium.Nodes.Count];
            var states = new List<ThermalDynamicState>();
            var indices = new List<int>();
            var fixedOwners = new List<ComponentInstanceId>();
            for (int i = 0; i < temperatures.Length; i++)
            {
                var node = equilibrium.Nodes[i];
                var row = equilibrium.FinalRows[i];
                if (row.Component != node.Component)
                    throw new ArgumentException("Thermal equilibrium row ordering changed.");
                temperatures[i] = row.SolvedKelvin;
                if (node.ThetaKelvinPerWatt == 0)
                {
                    fixedOwners.Add(node.Component);
                    continue;
                }
                double capacity = node.Kind == "diode" ? cap[node.Component].JoulesPerKelvin : node.CapacityJoulesPerKelvin ?? 0;
                if (!double.IsFinite(capacity) || capacity <= 0)
                    throw new ArgumentException("Every dynamic thermal node needs finite positive heat capacity.");
                indices.Add(i);
                states.Add(new ThermalDynamicState
                {
                    Component = node.Component, TemperatureKelvin = row.SolvedKelvin, CapacityJoulesPerKelvin = capacity,
                    CapacityBasis = node.Kind == "diode" ? cap[node.Component].Basis : "Configured resistor thermal capacity; see original attributed model"
                });
            }
            var trials = new List<ThermalDerivativeTrial>();
            var baseline = Trial(physical, diodes, equilibrium, temperatures, 0, -1, 0, trials, cancellation);
            for (int i = 0; i < baseline.Count; i++)
            {
                double expected = equilibrium.FinalRows[i].PowerWatts;
                double scale = Math.Max(expected, baseline[i]);
                if (scale > 0 && Math.Abs(expected / scale - baseline[i] / scale) > 1e-8)
                    throw new ArgumentException("Local derivative baseline did not reproduce accepted equilibrium powers.");
            }
            int n = states.Count;
            var jacobian = new double[n, n];
            bool agreement = true;
            double maximumDisagreement = 0;
            for (int col = 0; col < n; col++)
            {
                cancellation.ThrowIfCancellationRequested();
                int index = indices[col];
                var node = equilibrium.Nodes[index];
                double up = node.MaximumKelvin - temperatures[index];
                double down = temperatures[index] - node.MinimumKelvin;
                bool central = Math.Min(up, down) >= perturbationKelvin;
                double sign = up >= down ? 1 : -1;
                double h = central ? perturbationKelvin : Math.Min(perturbationKelvin, Math.Max(up, down));
                if (h < 1e-9)
                    throw new ArgumentException("No valid temperature interval remains for a local derivative.");
                var fullA = Trial(physical, diodes, equilibrium, temperatures, index, col, sign * h, trials, cancellation);
                var halfA = Trial(physical, diodes, equilibrium, temperatures, index, col, sign * h / 2, trials, cancellation);
                var fullB = central ? Trial(physical, diodes, equilibrium, temperatures, index, col, -sign * h, trials, cancellation) : baseline;
                var halfB = central ? Trial(physical, diodes, equilibrium, temperatures, index, col, -sign * h / 2, trials, cancellation) : baseline;
                states[col].PerturbationKelvin = h;
                states[col].DifferenceScheme = central ? "central h and h/2" : sign > 0 ? "forward h and h/2" : "backward h and h/2";
                for (int row = 0; row < n; row++)
                {
                    int observed = indices[row];
                    double full = Finite((fullA[observed] - fullB[observed]) / (sign * h * (central ? 2 : 1)));
                    double half = Finite((halfA[observed] - halfB[observed]) / (sign * h * (central ? 1 : .5)));
                    double difference = Finite(Math.Abs(full - half));
                    maximumDisagreement = Math.Max(maximumDisagreement, difference);
                    agreement &= difference <= 1e-9 + .01 * Math.Max(Math.Abs(full), Math.Abs(half));
                    jacobian[row, col] = half;
                }
            }
            var surfaceDerivatives = new ThermalSurfacePlan(equilibrium.Nodes, equilibrium.SurfaceBoundaries).AtTemperatures(temperatures);
            var conduction = new ThermalConductanceNetwork(equilibrium.Nodes, equilibrium.ThermalLinks).ConductanceLaplacian();
            var dynamics = new double[n, n];
            bool sufficientStable = true;
            double trace = 0;
            for (int row = 0; row < n; row++)
            {
                double radius = 0;
                for (int col = 0; col < n; col++)
                {
                    double cooling = conduction[indices[row], indices[col]];
                    if (row == col)
                        cooling += 1 / equilibrium.Nodes[indices[row]].ThetaKelvinPerWatt + surfaceDerivatives[indices[row]].DerivativeWattsPerKelvin;
                    dynamics[row, col] = Finite((jacobian[row, col] - cooling) / states[row].CapacityJoulesPerKelvin);
                    if (row != col)
                        radius = Finite(radius + Math.Abs(dynamics[row, col]));
                }
                states[row].GershgorinLowerPerSecond = Finite(dynamics[row, row] - radius);
                states[row].GershgorinUpperPerSecond = Finite(dynamics[row, row] + radius);
                sufficientStable &= states[row].GershgorinUpperPerSecond < -1e-9;
                trace = Finite(trace + dynamics[row, row]);
            }
            cancellation.ThrowIfCancellationRequested();
            return new MixedThermalLinearizationReport
            {
                StaticSusceptibility = ThermalStaticSusceptibility.Calculate(dynamics, states),
                CapacitySpecifications = new List<DiodeThermalCapacity>(capacities).AsReadOnly(),
                Equilibrium = equilibrium, States = states.AsReadOnly(), FixedTemperatureOwners = fixedOwners.AsReadOnly(), Trials = trials.AsReadOnly(),
                PowerJacobianWattsPerKelvin = jacobian, DynamicMatrixPerSecond = dynamics, MaximumDerivativeDisagreement = maximumDisagreement,
                DerivativeAgreementMet = agreement, TracePerSecond = trace, PlannedDenseWork = work,
                Classification = !agreement ? "INCONCLUSIVE: h / h/2 derivative agreement did not meet requested audit rule."
                    : sufficientStable ? "Sufficient local decay condition met for the computed linearization (all Gershgorin discs strictly left)."
                    : trace > 1e-9 ? "Computed linearization has positive trace: at least one eigenvalue has positive real part."
                    : "INCONCLUSIVE: sufficient local decay test not met; no instability conclusion from that failure."
            };
        }
    }
}
