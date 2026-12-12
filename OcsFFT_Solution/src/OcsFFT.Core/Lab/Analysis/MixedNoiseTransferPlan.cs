using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class MixedNoiseTransferPlan
    {
        private sealed class Channel
        {
            internal MixedNoiseEmitter Emitter;
            internal NetId A;
            internal NetId B;
            internal bool SeriesVoltage;
        }
        private readonly List<Channel> _channels = new List<Channel>();
        private readonly ElectrothermalMapCircuit _ambient;
        private readonly ElectrothermalMapCircuit _heated;
        private readonly ComponentInstanceId _probe;
        private readonly NetId _measured;
        private readonly NetId _reference;
        internal IReadOnlyList<MixedNoiseEmitter> Emitters { get; private set; }
        internal IReadOnlyList<DiodeDiffusionNoise> AmbientDiodeNoise { get; private set; }
        internal IReadOnlyList<DiodeDiffusionNoise> HeatedDiodeNoise { get; private set; }
        internal int SolvesPerFrequency => 2 * (1 + _channels.Count);
        internal static double Nonnegative(double value, string quantity)
        {
            if (!double.IsFinite(value) || value < 0)
                throw new ArgumentException("Mixed noise " + quantity + " exceeds finite/nonnegative support.");
            return value;
        }
        internal static double Weight(double frequency, double pole)
        {
            if (pole == 0)
                return 1;
            double ratio = frequency <= pole ? frequency / pole : pole / frequency;
            return frequency <= pole ? 1 / (1 + ratio * ratio) : ratio * ratio / (1 + ratio * ratio);
        }
        internal MixedNoiseTransferPlan(ElectrothermalMapCircuit ambient, ElectrothermalMapCircuit heated,
            MixedElectrothermalReport equilibrium, NetId measured, NetId reference)
        {
            _ambient = ambient;
            _heated = heated;
            _measured = measured;
            _reference = reference;
            var ids = new HashSet<ComponentInstanceId>();
            foreach (var element in ambient.Bias.Elements)
                ids.Add(element.Owner);
            foreach (var element in heated.Bias.Elements)
                ids.Add(element.Owner);
            _probe = new ComponentInstanceId("audit.mixednoise");
            int suffix = 0;
            while (ids.Contains(_probe))
                _probe = new ComponentInstanceId("audit.mixednoise." + (++suffix));
            var hotElements = new Dictionary<ComponentInstanceId, LabElement>();
            foreach (var element in heated.Elements)
                hotElements.Add(element.Owner, element);
            var temperatures = new Dictionary<ComponentInstanceId, MixedThermalNode>();
            var hotTemperatures = new Dictionary<ComponentInstanceId, double>();
            foreach (var node in equilibrium.Nodes)
            {
                temperatures.Add(node.Primitive, node);
                foreach (var row in equilibrium.FinalRows)
                    if (row.Component == node.Component)
                        hotTemperatures.Add(node.Primitive, row.SolvedKelvin);
            }
            foreach (var cold in ambient.Elements)
            {
                LabElement hot;
                if (!hotElements.TryGetValue(cold.Owner, out hot) || cold.Kind != hot.Kind || cold.NetA != hot.NetA || cold.NetB != hot.NetB)
                    throw new ArgumentException("Mixed-noise cold/hot physical topology changed.");
                bool resistor = cold.Kind == ElementKind.Resistor;
                bool series = cold.Kind == ElementKind.VoltageSource && cold.SeriesResistance != null;
                if (!resistor && !series)
                    continue;
                double coldR = resistor ? cold.Primary.Typ : cold.SeriesResistance.Typ;
                double hotR = resistor ? hot.Primary.Typ : hot.SeriesResistance.Typ;
                if (coldR == 0 && hotR == 0)
                    continue;
                if (coldR <= 0 || hotR <= 0)
                    throw new ArgumentException("Mixed noise requires positive matched physical noise resistances.");
                MixedThermalNode node;
                bool bound = resistor && temperatures.TryGetValue(cold.Owner, out node);
                // Source Rs and unbound equivalent-circuit resistors stay at scenario
                // ambient. Diode derivative resistors are absent from this physical list.
                double ta = equilibrium.Nodes[0].AmbientKelvin;
                double th = ta;
                ComponentInstanceId thermalOwner = default(ComponentInstanceId);
                string basis = "Unbound physical resistor/source series resistance held at scenario ambient; no inferred package coupling";
                if (bound)
                {
                    node = temperatures[cold.Owner];
                    ta = node.AmbientKelvin;
                    th = hotTemperatures[cold.Owner];
                    thermalOwner = node.Component;
                    basis = node.Basis;
                }
                var emitter = new MixedNoiseEmitter
                {
                    Primitive = cold.Owner,
                    ThermalOwner = thermalOwner,
                    Mechanism = series ? "physical source Rs Johnson voltage" : "physical resistor Johnson Norton current",
                    InputUnit = series ? "V^2/Hz" : "A^2/Hz",
                    AmbientKelvin = ta,
                    HeatedKelvin = th,
                    AmbientResistanceOhms = coldR,
                    HeatedResistanceOhms = hotR,
                    AmbientInputDensity = Nonnegative(series ? 4 * DiodeModel.Boltzmann * ta * coldR : 4 * DiodeModel.Boltzmann * ta / coldR, "ambient Johnson density"),
                    HeatedInputDensity = Nonnegative(series ? 4 * DiodeModel.Boltzmann * th * hotR : 4 * DiodeModel.Boltzmann * th / hotR, "heated Johnson density"),
                    TemperatureBasis = basis
                };
                _channels.Add(new Channel { Emitter = emitter, A = cold.NetA, B = cold.NetB, SeriesVoltage = series });
            }
            var coldModels = new List<DiodeDiffusionNoise>();
            var hotModels = new List<DiodeDiffusionNoise>();
            foreach (var cold in ambient.Diodes)
            {
                DiodeElement hot = null;
                foreach (var diode in heated.Diodes)
                    if (diode.Owner == cold.Owner)
                        hot = diode;
                if (hot == null || hot.Anode != cold.Anode || hot.Cathode != cold.Cathode)
                    throw new ArgumentException("Mixed-noise diode topology changed.");
                var a = Noise(cold, ambient.Bias);
                var b = Noise(hot, heated.Bias);
                coldModels.Add(a);
                hotModels.Add(b);
                AddDiode(cold, hot, a.TerminalShotDensity, b.TerminalShotDensity,
                    "n=1 bidirectional terminal diffusion shot current");
                AddDiode(cold, hot, a.SeriesResistorTerminalDensity, b.SeriesResistorTerminalDensity,
                    "diode internal Rs terminal-equivalent Johnson current");
            }
            AmbientDiodeNoise = coldModels.AsReadOnly();
            HeatedDiodeNoise = hotModels.AsReadOnly();
            var emitters = new List<MixedNoiseEmitter>();
            foreach (var channel in _channels)
                emitters.Add(channel.Emitter);
            if (emitters.Count < 1 || emitters.Count > 4096)
                throw new ArgumentException("Mixed-noise plan supports 1..4096 stable source/mechanism identities.");
            Emitters = emitters.AsReadOnly();
        }
        private static DiodeDiffusionNoise Noise(DiodeElement diode, BiasedAcCircuit bias)
        {
            foreach (var readback in bias.Diodes)
                if (readback.Component == diode.Owner)
                    return DiodeDiffusionNoise.AtBias(diode, readback);
            throw new ArgumentException("Mixed-noise diode has no common DC readback.");
        }
        private void AddDiode(DiodeElement cold, DiodeElement hot, double coldDensity, double hotDensity, string mechanism)
        {
            _channels.Add(new Channel
            {
                A = cold.Anode,
                B = cold.Cathode,
                Emitter = new MixedNoiseEmitter
                {
                    Primitive = cold.Owner,
                    ThermalOwner = cold.Owner,
                    Mechanism = mechanism,
                    InputUnit = "A^2/Hz",
                    AmbientKelvin = cold.Model.TemperatureKelvin,
                    HeatedKelvin = hot.Model.TemperatureKelvin,
                    AmbientInputDensity = Nonnegative(coldDensity, "ambient terminal noise"),
                    HeatedInputDensity = Nonnegative(hotDensity, "heated terminal noise"),
                    TemperatureBasis = "Accepted common diode temperature/bias; terminal conversion includes internal Rs attenuation, not junction-current injection"
                }
            });
        }
        private AcPoint Solve(ElectrothermalMapCircuit circuit, Channel channel, double frequency)
        {
            var elements = new List<LabElement>(circuit.Bias.Elements);
            var drives = new Dictionary<ComponentInstanceId, AcExcitation>();
            if (channel != null)
            {
                if (channel.SeriesVoltage)
                {
                    drives.Add(channel.Emitter.Primitive, new AcExcitation(1, 0));
                }
                else
                {
                    elements.Add(new LabElement(_probe, ElementKind.CurrentSource, channel.A, channel.B, null,
                        ParameterSpec.Exact("noise transfer", "A", 0, new Provenance(SourceKind.UserDefined,
                            "Unit transfer normalization only; no physical large-signal source"))));
                    drives.Add(_probe, new AcExcitation(1, 0));
                }
            }
            AssemblyFailure failure;
            string detail;
            var response = AcAnalysis.AtFrequency(elements, circuit.Physical.Graph, frequency, _measured, _reference,
                out failure, out detail, drives);
            if (!response.HasValue)
                throw new ArgumentException("Mixed-noise transfer refused: " + detail);
            return response.Value;
        }
        internal IReadOnlyList<IReadOnlyList<CircuitNoiseRow>> AtFrequency(double frequency, double receiverPole, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Solve(_ambient, null, frequency);
            Solve(_heated, null, frequency);
            var cc = new List<CircuitNoiseRow>();
            var ch = new List<CircuitNoiseRow>();
            var hc = new List<CircuitNoiseRow>();
            var hh = new List<CircuitNoiseRow>();
            double weight = Weight(frequency, receiverPole);
            foreach (var channel in _channels)
            {
                token.ThrowIfCancellationRequested();
                var cold = Solve(_ambient, channel, frequency);
                var hot = Solve(_heated, channel, frequency);
                double ca = ElectrothermalMapCircuit.Magnitude(cold.Real, cold.Imaginary);
                double ha = ElectrothermalMapCircuit.Magnitude(hot.Real, hot.Imaginary);
                double cg = Nonnegative(ca * ca, "cold transfer gain squared");
                double hg = Nonnegative(ha * ha, "hot transfer gain squared");
                var emitter = channel.Emitter;
                cc.Add(Row(emitter, emitter.AmbientInputDensity, cg, weight));
                ch.Add(Row(emitter, emitter.HeatedInputDensity, cg, weight));
                hc.Add(Row(emitter, emitter.AmbientInputDensity, hg, weight));
                hh.Add(Row(emitter, emitter.HeatedInputDensity, hg, weight));
            }
            return new List<IReadOnlyList<CircuitNoiseRow>> { cc.AsReadOnly(), ch.AsReadOnly(), hc.AsReadOnly(), hh.AsReadOnly() }.AsReadOnly();
        }
        private static CircuitNoiseRow Row(MixedNoiseEmitter emitter, double input, double gain, double weight)
        {
            return new CircuitNoiseRow
            {
                Primitive = emitter.Primitive,
                Model = emitter.Mechanism,
                OutputPowerDensity = Nonnegative(input * gain * weight, "receiver-weighted output density")
            };
        }
    }
}
