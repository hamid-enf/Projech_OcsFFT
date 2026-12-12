using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class DiodeChargeNetwork
    {
        internal CircuitGraph Graph { get; } = new CircuitGraph();
        internal List<LabElement> Elements { get; } = new List<LabElement>();
        internal Dictionary<ComponentInstanceId, NetId> Junctions { get; } = new Dictionary<ComponentInstanceId, NetId>();
        private readonly HashSet<ComponentInstanceId> _owners = new HashSet<ComponentInstanceId>();
        private ComponentInstanceId Owner(ComponentInstanceId diode, string suffix)
        {
            string root = "$charge." + diode.Value + "." + suffix;
            var candidate = new ComponentInstanceId(root);
            int serial = 0;
            while (!_owners.Add(candidate))
                candidate = new ComponentInstanceId(root + "." + (++serial));
            return candidate;
        }
        private NetId Junction(ComponentInstanceId diode)
        {
            string root = "$charge." + diode.Value + ".junction";
            var candidate = new NetId(root);
            int serial = 0;
            while (Graph.Net(candidate) != null)
                candidate = new NetId(root + "." + (++serial));
            Graph.AddNet(candidate, false);
            return candidate;
        }
        private static ParameterSpec Parameter(string name, string unit, double value, DiodeElement diode,
            DiodeChargeSpecification specification)
        {
            var parameter = ParameterSpec.Exact(name, unit, value,
                new Provenance(SourceKind.UserDefined, "Explicit charge AC derived primitive: " + specification.Basis));
            double lower = double.Epsilon;
            double upper = specification.MaximumFrequencyHz;
            foreach (var coefficient in new[] { diode.Model.SaturationCurrent, diode.Model.Emission, diode.Model.SeriesResistance })
                if (coefficient?.FrequencyValidity != null)
                {
                    lower = Math.Max(lower, coefficient.FrequencyValidity.Min ?? 0);
                    upper = Math.Min(upper, coefficient.FrequencyValidity.Max ?? double.MaxValue);
                }
            if (lower >= upper)
                throw new ArgumentException("Diode charge and conduction coefficient frequency validity bands do not overlap.");
            parameter.ValidWithinFrequency(lower, upper);
            return parameter;
        }
        internal DiodeChargeNetwork(CircuitGraph graph, BiasedAcCircuit biased, IList<DiodeElement> diodes,
            IReadOnlyList<DiodeChargeSpecification> specifications, IReadOnlyList<DiodeChargeBias> biases, bool includeCharge = true)
        {
            foreach (var net in graph.Nets)
                Graph.AddNet(net.Id, net.IsGround);
            var diodeOwners = new HashSet<ComponentInstanceId>();
            foreach (var diode in diodes)
                diodeOwners.Add(diode.Owner);
            foreach (var element in biased.Elements)
            {
                _owners.Add(element.Owner);
                if (!diodeOwners.Contains(element.Owner))
                    Elements.Add(element);
            }
            for (int i = 0; i < specifications.Count; i++)
            {
                var specification = specifications[i];
                var bias = biases[i];
                DiodeElement diode = null;
                foreach (var candidate in diodes)
                    if (candidate.Owner == specification.Owner)
                        diode = candidate;
                if (diode == null || diode.Owner != bias.Owner)
                    throw new ArgumentException("Charge expansion has unmatched diode/specification/bias identity.");
                var junction = bias.SeriesOhms > 0 ? Junction(diode.Owner) : diode.Anode;
                Junctions.Add(diode.Owner, junction);
                if (bias.SeriesOhms > 0)
                    Elements.Add(new LabElement(Owner(diode.Owner, "rs"), ElementKind.Resistor, diode.Anode, junction,
                        Parameter("internal Rs", "ohm", bias.SeriesOhms, diode, specification)));
                if (bias.JunctionConductanceSiemens > 0)
                {
                    double resistance = 1 / bias.JunctionConductanceSiemens;
                    if (!double.IsFinite(resistance) || resistance <= 0)
                        throw new ArgumentException("Junction differential resistance is outside finite support; no invented gmin.");
                    Elements.Add(new LabElement(Owner(diode.Owner, "gj"), ElementKind.Resistor, junction, diode.Cathode,
                        Parameter("junction differential R", "ohm", resistance, diode, specification)));
                }
                if (includeCharge && bias.Charge.TotalFarads > 0)
                    Elements.Add(new LabElement(Owner(diode.Owner, "cq"), ElementKind.Capacitor, junction, diode.Cathode,
                        Parameter("dQjunction/dV", "F", bias.Charge.TotalFarads, diode, specification)));
                if (bias.JunctionConductanceSiemens == 0 && (!includeCharge || bias.Charge.TotalFarads == 0))
                    throw new ArgumentException("Charge junction is numerically open in both charge and conduction; no hidden stabilizer inserted.");
            }
        }
    }
}
