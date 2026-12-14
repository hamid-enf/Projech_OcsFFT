using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class JunctionNoiseNetwork
    {
        internal DiodeChargeNetwork Charged { get; private set; }
        internal DiodeChargeNetwork Memoryless { get; private set; }
        internal IReadOnlyList<DiodeChargeBias> Biases { get; private set; }
        internal IReadOnlyList<JunctionNoiseSource> Sources { get; private set; }
        internal double BiasResidual { get; private set; }
        internal double Work { get; private set; }
        private ComponentInstanceId _injection;
        internal JunctionNoiseNetwork(CircuitGraph graph, IList<LabElement> primitives, ValueMap values,
            IList<DiodeElement> diodes, JunctionNoiseRequest request, double ambient, CancellationToken cancellation)
        {
            if (graph == null || primitives == null || values == null || diodes == null || request == null ||
                !double.IsFinite(ambient) || ambient <= -273.15 || diodes.Count != request.Specifications.Count)
                throw new ArgumentException("Junction noise requires matched physical circuit and diode specifications.");
            foreach (var net in new[] { request.OutputA, request.OutputB, request.Reference })
                if (graph.Net(net) == null)
                    throw new ArgumentException("Junction noise output/reference is undeclared.");
            var copiedGraph = new CircuitGraph();
            foreach (var net in graph.Nets)
                copiedGraph.AddNet(net.Id, net.IsGround);
            var valueCopy = new ValueMap();
            foreach (var id in values.Ids)
            {
                PartValue value;
                if (values.TryGet(id, out value))
                    valueCopy.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive, value.SourceDefinition, value.Junction, value.Magnetic, value.Potentiometer));
            }
            var physical = PassiveNetwork.Compile(copiedGraph, new List<LabElement>(primitives), valueCopy, ambient);
            if (physical.ThermalBindings.Count > 0 && !request.AcceptFrozenThermalModels)
                throw new ArgumentException("Configured thermal feedback requires explicit frozen policy; junction noise does not solve thermal equilibrium.");
            int branches = 0, sourceCount = 0;
            foreach (var element in physical.Elements)
            {
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches++;
                if (element.Kind == ElementKind.Resistor || element.Kind == ElementKind.VoltageSource && element.SeriesResistance != null)
                    sourceCount++;
            }
            foreach (var diode in diodes)
            {
                if (diode == null || diode.Model.Emission.Typ != 1)
                    throw new ArgumentException("White diffusion-noise assumption requires n exactly 1 for EVERY diode, including zero TT models.");
                sourceCount += diode.Model.SeriesResistance != null && diode.Model.SeriesResistance.Typ > 0 ? 2 : 1;
            }
            double order = Math.Max(1, physical.Graph.Nets.Count + branches + 2 * diodes.Count);
            Work = (100 + 2.0 * request.Band.Points * sourceCount) * Math.Pow(2 * order, 3);
            if (!double.IsFinite(Work) || Work > 2e8 || (long)request.Band.Points * sourceCount > 16384 || sourceCount > 256)
                throw new ArgumentException("Junction noise complete bias/paired source solve/retention budget exceeded.");
            cancellation.ThrowIfCancellationRequested();
            var diodeCopy = new List<DiodeElement>(diodes);
            var biased = BiasedAcCircuit.Create(physical.Graph, physical.Elements, diodeCopy, physical.StorageBindings, true);
            BiasResidual = biased.BiasResidual;
            var biases = new List<DiodeChargeBias>();
            foreach (var spec in request.Specifications)
            {
                DiodeElement diode = null;
                DiodeBiasReadback readback = null;
                foreach (var candidate in diodeCopy)
                    if (candidate.Owner == spec.Owner)
                        diode = candidate;
                foreach (var row in biased.Diodes)
                    if (row.Component == spec.Owner)
                        readback = row;
                if (diode == null || readback == null)
                    throw new ArgumentException("Charge/noise specification has no accepted diode bias.");
                biases.Add(DiodeChargeAudit.Bias(diode, readback, spec, request.DerivativeStepVolts));
            }
            Biases = biases.AsReadOnly();
            Charged = new DiodeChargeNetwork(physical.Graph, biased, diodeCopy, request.Specifications, Biases);
            Memoryless = new DiodeChargeNetwork(physical.Graph, biased, diodeCopy, request.Specifications, Biases, false);
            var sources = new List<JunctionNoiseSource>();
            foreach (var element in physical.Elements)
            {
                if (element.Kind == ElementKind.Resistor)
                    AddResistor(sources, element.Owner, JunctionNoiseKind.PhysicalResistor, element.NetA, element.NetB,
                        element.Primary.Typ, ambient + 273.15, element.Primary.Provenance.ToString());
                if (element.Kind == ElementKind.VoltageSource && element.SeriesResistance != null)
                {
                    double resistance = element.SeriesResistance.Typ;
                    if (!double.IsFinite(resistance) || resistance < 0)
                        throw new ArgumentException("Source series noise resistance must be finite and nonnegative.");
                    if (resistance > 0)
                        sources.Add(new JunctionNoiseSource
                        {
                            Owner = element.Owner,
                            Kind = JunctionNoiseKind.SourceSeriesResistance,
                            Positive = element.NetA,
                            Negative = element.NetB,
                            InputDensity = JunctionNoiseAlgebra.Positive(4 * DiodeModel.Boltzmann * (ambient + 273.15) * resistance),
                            InputUnit = "V2/Hz",
                            TemperatureKelvin = ambient + 273.15,
                            Basis = element.SeriesResistance.Provenance.ToString()
                        });
                }
            }
            foreach (var bias in Biases)
            {
                DiodeElement diode = null;
                foreach (var candidate in diodeCopy)
                    if (candidate.Owner == bias.Owner)
                        diode = candidate;
                double forward = bias.SaturationAmperes * Math.Exp(bias.JunctionVolts / bias.Nvt);
                sources.Add(new JunctionNoiseSource
                {
                    Owner = bias.Owner,
                    Kind = JunctionNoiseKind.JunctionShot,
                    Positive = Charged.Junctions[bias.Owner],
                    Negative = diode.Cathode,
                    InputDensity = JunctionNoiseAlgebra.Positive(2 * DiodeModel.ElementaryCharge * (forward + bias.SaturationAmperes)),
                    InputUnit = "A2/Hz",
                    TemperatureKelvin = bias.TemperatureKelvin,
                    Basis = "Independent forward + reverse carrier streams; explicit white low-frequency n=1 assumption: " + request.Basis
                });
                if (bias.SeriesOhms > 0)
                    AddResistor(sources, bias.Owner, JunctionNoiseKind.DiodeSeriesResistance, diode.Anode,
                        Charged.Junctions[bias.Owner], bias.SeriesOhms, bias.TemperatureKelvin, bias.ConductionBasis);
            }
            Sources = sources.AsReadOnly();
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var element in Charged.Elements)
                owners.Add(element.Owner);
            _injection = new ComponentInstanceId("$junction.noise.transfer");
            int suffix = 0;
            while (owners.Contains(_injection))
                _injection = new ComponentInstanceId("$junction.noise.transfer." + (++suffix));
        }
        private static void AddResistor(List<JunctionNoiseSource> rows, ComponentInstanceId owner, JunctionNoiseKind kind,
            NetId a, NetId b, double resistance, double kelvin, string basis)
        {
            if (!double.IsFinite(resistance) || resistance <= 0 || !double.IsFinite(kelvin) || kelvin <= 0)
                throw new ArgumentException("Classical Johnson source requires positive finite R and T.");
            rows.Add(new JunctionNoiseSource
            {
                Owner = owner,
                Kind = kind,
                Positive = a,
                Negative = b,
                InputDensity = JunctionNoiseAlgebra.Positive(4 * DiodeModel.Boltzmann * kelvin / resistance),
                InputUnit = "A2/Hz",
                TemperatureKelvin = kelvin,
                Basis = basis
            });
        }
        private DiodeChargeAcSolution Solve(DiodeChargeNetwork network, JunctionNoiseSource source, double frequency)
        {
            var elements = new List<LabElement>(network.Elements);
            var drives = new Dictionary<ComponentInstanceId, AcExcitation>();
            if (source.SeriesVoltage)
                drives.Add(source.Owner, new AcExcitation(1, 0));
            else
            {
                elements.Add(new LabElement(_injection, ElementKind.CurrentSource, source.Positive, source.Negative, null,
                    ParameterSpec.Exact("unit noise transfer", "A", 0, new Provenance(SourceKind.UserDefined,
                        "Mathematical 1 A normalization, not a physical large signal"))));
                drives.Add(_injection, new AcExcitation(1, 0));
            }
            return new DiodeChargeAcSolution(network.Graph, elements, frequency, drives);
        }
        internal JunctionNoiseTransfer Transfer(JunctionNoiseSource source, double frequency, JunctionNoiseRequest request,
            CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var charged = Solve(Charged, source, frequency);
            cancellation.ThrowIfCancellationRequested();
            var memoryless = Solve(Memoryless, source, frequency);
            return new JunctionNoiseTransfer
            {
                ChargedA = charged.Voltage(request.OutputA) - charged.Voltage(request.Reference),
                ChargedB = charged.Voltage(request.OutputB) - charged.Voltage(request.Reference),
                MemorylessA = memoryless.Voltage(request.OutputA) - memoryless.Voltage(request.Reference),
                MemorylessB = memoryless.Voltage(request.OutputB) - memoryless.Voltage(request.Reference),
                MaximumRelativeResidual = Math.Max(charged.MaximumRelativeResidual, memoryless.MaximumRelativeResidual)
            };
        }
    }
}
