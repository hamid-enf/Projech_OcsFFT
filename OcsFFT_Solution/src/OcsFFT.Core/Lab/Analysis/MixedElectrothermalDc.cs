using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedThermalRow
    {
        public int Iteration { get; internal set; }
        public ComponentInstanceId Component { get; internal set; }
        public ComponentInstanceId Primitive { get; internal set; }
        public string Kind { get; internal set; }
        public double SolvedKelvin { get; internal set; }
        public double TargetKelvin { get; internal set; }
        public double ResidualKelvin { get; internal set; }
        public double PowerWatts { get; internal set; }
        public double ConductedOutWatts { get; internal set; }
        public double SurfaceOutWatts { get; internal set; }
        public double Voltage { get; internal set; }
        public double Current { get; internal set; }
        public double? ResistanceOhms { get; internal set; }
        public double ElectricalResidual { get; internal set; }
    }
    public sealed class MixedThermalNode
    {
        public ComponentInstanceId Component { get; internal set; }
        public ComponentInstanceId Primitive { get; internal set; }
        public string Kind { get; internal set; }
        public double ThetaKelvinPerWatt { get; internal set; }
        public double AmbientKelvin { get; internal set; }
        public double MinimumKelvin { get; internal set; }
        public double MaximumKelvin { get; internal set; }
        public string Basis { get; internal set; }
        public double? NominalResistanceOhms { get; internal set; }
        public double? TcrPerKelvin { get; internal set; }
        public double? CapacityJoulesPerKelvin { get; internal set; }
    }
    public sealed partial class MixedElectrothermalReport
    {
        public IReadOnlyList<MixedThermalNode> Nodes { get; internal set; }
        public IReadOnlyList<MixedThermalRow> History { get; internal set; }
        public IReadOnlyList<MixedThermalRow> FinalRows { get; internal set; }
        public DiodeThermalSettings Settings { get; internal set; }
        public bool EquilibriumResidualMet { get; internal set; }
        public int ElectricalSolves { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
        public double MaximumResidualKelvin { get; internal set; }
        public string StopReason { get; internal set; }
        public IReadOnlyList<ThermalConductanceLink> ThermalLinks { get; internal set; }
        public IReadOnlyList<ThermalLinkFlow> LinkHistory { get; internal set; }
        public IReadOnlyList<ThermalSurfaceBoundary> SurfaceBoundaries { get; internal set; }
    }
    public static class MixedElectrothermalDc
    {
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Mixed electrothermal arithmetic exceeds finite support.");
            return value;
        }
        private static void Inside(double temperature, MixedThermalNode node)
        {
            if (!double.IsFinite(temperature) || temperature < node.MinimumKelvin || temperature > node.MaximumKelvin)
                throw new ArgumentException("Mixed thermal iterate outside declared range: " + node.Component + "; no physical runaway conclusion is implied.");
        }
        private static DiodeElement Heated(DiodeElement diode, double temperature)
        {
            var model = diode.Model;
            if(model.Extension!=null) throw new ArgumentException("This thermal analysis has forward-PN derivative/heat assumptions; extended junction requires a separate thermal model.");
            if(model.Extension?.HasOpticalDrive==true) throw new ArgumentException("Optically driven junction heat requires an explicit optical-energy ledger; terminal V×I is not the heat input.");
            var updated = new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance,
                temperature, model.ReferenceTemperatureKelvin,model.Extension);
            double saturation = updated.SaturationCurrentAt(temperature);
            if (!double.IsFinite(saturation) || saturation <= 0)
                throw new ArgumentException("Mixed thermal diode temperature scaling is outside finite support: " + diode.Owner);
            return new DiodeElement(diode.Owner, diode.Anode, diode.Cathode, updated);
        }
        private static List<MixedThermalNode> Nodes(PassiveNetwork physical, IList<DiodeElement> diodes,
            IReadOnlyList<DiodeThermalSpecification> specs, double ambient)
        {
            if (diodes == null || diodes.Count < 1 || specs == null || specs.Count != diodes.Count ||
                physical.ThermalBindings.Count < 1 || diodes.Count + physical.ThermalBindings.Count > 64)
                throw new ArgumentException("Mixed solve needs at least one thermal resistor and diode, exactly one diode spec each, at most 64 total thermal nodes.");
            var result = new List<MixedThermalNode>();
            var owners = new HashSet<ComponentInstanceId>();
            var primitives = new HashSet<ComponentInstanceId>();
            foreach (var binding in physical.ThermalBindings)
            {
                if (binding == null || !owners.Add(binding.Owner) || !primitives.Add(binding.Primitive))
                    throw new ArgumentException("Duplicate/null mixed resistor thermal identity.");
                foreach (var parameter in binding.Model.Parameters)
                    if (parameter.Validity != null && !parameter.Validity.Contains(parameter.Typ))
                        throw new ArgumentException("Thermal resistor coefficient outside declared validity: " + binding.Owner);
                if (!double.IsFinite(binding.Tcr.Typ) || binding.Tcr.Validity != null && !binding.Tcr.Validity.Contains(binding.Tcr.Typ) ||
                    binding.Nominal.Validity != null && !binding.Nominal.Validity.Contains(binding.Nominal.Typ))
                    throw new ArgumentException("Mixed thermal resistor nominal/TCR outside declared validity.");
                var node = new MixedThermalNode
                {
                    Component = binding.Owner, Primitive = binding.Primitive, Kind = "resistor",
                    ThetaKelvinPerWatt = binding.Model.Resistance.Typ, AmbientKelvin = binding.AmbientCelsius + 273.15,
                    MinimumKelvin = binding.AmbientCelsius + 273.15, MaximumKelvin = binding.Model.MaximumCelsius.Typ + 273.15,
                    NominalResistanceOhms = binding.Nominal.Typ, TcrPerKelvin = binding.Tcr.Typ,
                    CapacityJoulesPerKelvin = binding.Model.Capacity.Typ,
                    Basis = "theta: " + binding.Model.Resistance.Provenance + "; TCR: " + binding.Tcr.Provenance +
                        "; nominal R: " + binding.Nominal.Provenance + "; limit: " + binding.Model.MaximumCelsius.Provenance + "; capacity: " + binding.Model.Capacity.Provenance
                };
                Inside(node.AmbientKelvin, node);
                result.Add(node);
            }
            var specifications = new Dictionary<ComponentInstanceId, DiodeThermalSpecification>();
            foreach (var spec in specs)
            {
                if (spec == null || specifications.ContainsKey(spec.Component))
                    throw new ArgumentException("Null/duplicate mixed diode thermal specification.");
                specifications.Add(spec.Component, spec);
            }
            foreach (var diode in diodes)
            {
                DiodeThermalSpecification spec;
                if (diode == null || !owners.Add(diode.Owner) || !primitives.Add(diode.Owner) ||
                    !specifications.TryGetValue(diode.Owner, out spec))
                    throw new ArgumentException("Null/duplicate/unmatched diode in mixed thermal solve.");
                var node = new MixedThermalNode
                {
                    Component = diode.Owner, Primitive = diode.Owner, Kind = "diode",
                    ThetaKelvinPerWatt = spec.KelvinPerWatt, AmbientKelvin = ambient,
                    MinimumKelvin = spec.MinimumKelvin, MaximumKelvin = spec.MaximumKelvin, Basis = spec.Basis
                };
                Inside(ambient, node);
                result.Add(node);
            }
            return result;
        }
        private static List<LabElement> ResistorsAt(PassiveNetwork physical, int[] positions, double[] temperatures)
        {
            var elements = new List<LabElement>(physical.Elements);
            for (int i = 0; i < physical.ThermalBindings.Count; i++)
            {
                var binding = physical.ThermalBindings[i];
                int position = positions[i];
                if (position < 0)
                    throw new ArgumentException("Missing mixed thermal resistor primitive: " + binding.Primitive);
                var element = elements[position];
                if (element.Kind != ElementKind.Resistor)
                    throw new ArgumentException("Thermal resistor primitive is not a resistor.");
                elements[position] = new LabElement(element.Owner, element.Kind, element.NetA, element.NetB,
                    binding.AtTemperature(temperatures[i] - 273.15));
            }
            return elements;
        }
        public static MixedElectrothermalReport Solve(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications,
            double ambientCelsius, DiodeThermalSettings settings, CancellationToken cancellation = default(CancellationToken),
            IReadOnlyList<ThermalConductanceLink> thermalLinks = null, IReadOnlyList<ThermalSurfaceBoundary> surfaceBoundaries = null)
        {
            if (graph == null || primitives == null || values == null || settings == null ||
                !double.IsFinite(ambientCelsius) || ambientCelsius <= -273.15)
                throw new ArgumentException("Mixed electrothermal DC needs a circuit, settings and positive absolute ambient temperature.");
            cancellation.ThrowIfCancellationRequested();
            var physical = PassiveNetwork.Compile(graph, new List<LabElement>(primitives), values, ambientCelsius);
            var nodes = Nodes(physical, diodes, specifications, ambientCelsius + 273.15);
            var conduction = new ThermalConductanceNetwork(nodes, thermalLinks ?? new List<ThermalConductanceLink>());
            var surfacePlan = new ThermalSurfacePlan(nodes, surfaceBoundaries ?? new List<ThermalSurfaceBoundary>());
            var linkHistory = new List<ThermalLinkFlow>();
            var diagonalFactors = conduction.IterationDiagonalFactors(nodes);
            int countR = physical.ThermalBindings.Count;
            int branches = 0;
            foreach (var element in physical.Elements)
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches++;
            double order = Math.Max(1, physical.Graph.Nets.Count + branches);
            double work = settings.MaximumIterations * 100.0 * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole mixed electrothermal iteration schedule exceeds dense/bias work budget.");
            var original = new List<DiodeElement>(diodes);
            var temperatures = new double[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
                temperatures[i] = nodes[i].AmbientKelvin;
            var history = new List<MixedThermalRow>();
            var final = new List<MixedThermalRow>();
            int solves = 0;
            bool met = false;
            double maximumResidual = 0;
            var primitiveIndex = new Dictionary<ComponentInstanceId,int>(physical.Elements.Count);
            for (int i = 0; i < physical.Elements.Count; i++)
                if (!primitiveIndex.TryAdd(physical.Elements[i].Owner,i))
                    throw new ArgumentException("Duplicate AC primitive owner: "+physical.Elements[i].Owner);
            var resistorPositions = new int[countR];
            for (int i = 0; i < countR; i++)
                if (!primitiveIndex.TryGetValue(physical.ThermalBindings[i].Primitive,out resistorPositions[i]))
                    resistorPositions[i] = -1;
            var diodeBiases = new Dictionary<ComponentInstanceId, DiodeBiasReadback>(original.Count);
            for (int iteration = 0; iteration < settings.MaximumIterations; iteration++)
            {
                cancellation.ThrowIfCancellationRequested();
                var elements = ResistorsAt(physical, resistorPositions, temperatures);
                var junctions = new List<DiodeElement>();
                for (int i = 0; i < original.Count; i++)
                    junctions.Add(Heated(original[i], temperatures[countR + i]));
                var bias = BiasedAcCircuit.Create(physical.Graph, elements, junctions, physical.StorageBindings, true);
                solves++;
                var op = bias.OperatingPoint;
                if (op == null || !op.Ok)
                    throw new ArgumentException("Mixed thermal iteration requires accepted actual common DC solve.");
                diodeBiases.Clear();
                foreach (var row in bias.Diodes)
                    diodeBiases.Add(row.Component, row);
                final.Clear();
                met = true;
                maximumResidual = 0;
                double totalPower = 0;
                var surfaceExchange = surfacePlan.AtTemperatures(temperatures);
                var heatExchange = conduction.AtTemperatures(temperatures, iteration);
                linkHistory.AddRange(heatExchange.Flows);
                for (int i = 0; i < nodes.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var node = nodes[i];
                    Inside(temperatures[i], node);
                    double voltage;
                    double current;
                    double? resistance = null;
                    if (i < countR)
                    {
                        var element = elements[resistorPositions[i]];
                        voltage = Finite(TransientSolver.ElementVoltage(op.System, op.X, element));
                        resistance = element.Primary.Typ;
                        current = Finite(voltage / resistance.Value);
                    }
                    else
                    {
                        var row = diodeBiases[node.Component];
                        var diode = junctions[i - countR];
                        voltage = row.Voltage;
                        current = row.Current;
                        double junction = Finite(voltage - current * (diode.Model.SeriesResistance?.Typ ?? 0));
                        diode.Model.CheckValidity(junction);
                        if (diode.Model.CriticalVoltage <= 0 || junction > diode.Model.CriticalVoltage)
                            throw new ArgumentException("Mixed thermal solve refuses diode numerical critical-voltage continuation.");
                    }
                    double power = Finite(voltage * current);
                    if (power < 0)
                        throw new ArgumentException("Negative dissipated power is outside mixed passive thermal lump model.");
                    totalPower = Finite(totalPower + power);
                    double target = Finite(node.AmbientKelvin + node.ThetaKelvinPerWatt * (power - heatExchange.NetOutwardWatts[i] - surfaceExchange[i].OutwardWatts));
                    double residual = Finite(target - temperatures[i]);
                    maximumResidual = Math.Max(maximumResidual, Math.Abs(residual));
                    met &= Math.Abs(residual) <= settings.ResidualToleranceKelvin;
                    var reading = new MixedThermalRow
                    {
                        Iteration = iteration, Component = node.Component, Primitive = node.Primitive, Kind = node.Kind,
                        SolvedKelvin = temperatures[i], TargetKelvin = target, ResidualKelvin = residual,
                        PowerWatts = power, SurfaceOutWatts = surfaceExchange[i].OutwardWatts, ConductedOutWatts = heatExchange.NetOutwardWatts[i], Voltage = voltage, Current = current, ResistanceOhms = resistance,
                        ElectricalResidual = bias.BiasResidual
                    };
                    final.Add(reading);
                    history.Add(reading);
                }
                if (met || iteration == settings.MaximumIterations - 1)
                    break;
                for (int i = 0; i < nodes.Count; i++)
                {
                    double step = settings.Relaxation * final[i].ResidualKelvin /
                        (diagonalFactors[i] + nodes[i].ThetaKelvinPerWatt * surfaceExchange[i].DerivativeWattsPerKelvin);
                    step = Math.Max(-settings.MaximumStepKelvin, Math.Min(settings.MaximumStepKelvin, step));
                    double next = Finite(temperatures[i] + step);
                    Inside(next, nodes[i]);
                    if (next == temperatures[i] && Math.Abs(final[i].ResidualKelvin) > settings.ResidualToleranceKelvin)
                        throw new ArgumentException("Mixed thermal iterate is numerically indistinct before residual acceptance.");
                    temperatures[i] = next;
                }
            }
            cancellation.ThrowIfCancellationRequested();
            return new MixedElectrothermalReport
            {
                SurfaceBoundaries = surfacePlan.Models, ThermalLinks = conduction.Links, LinkHistory = linkHistory.AsReadOnly(),
                Nodes = nodes.AsReadOnly(), History = history.AsReadOnly(), FinalRows = final.AsReadOnly(), Settings = settings,
                ElectricalSolves = solves, EquilibriumResidualMet = met, MaximumResidualKelvin = maximumResidual, PlannedDenseWork = work,
                StopReason = met ? "Every resistor and diode actual thermal residual met at one common accepted electrical bias."
                    : "Iteration limit reached; NO mixed equilibrium accepted. Last solved iterates are diagnostic only."
            };
        }
    }
}
