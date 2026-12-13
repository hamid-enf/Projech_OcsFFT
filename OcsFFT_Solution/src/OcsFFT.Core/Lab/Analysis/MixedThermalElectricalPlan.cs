using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    // One electrical topology for one local thermal derivative/evolution run.
    // Only indices are prepared. Every trial still constructs temperature-
    // specific resistor/diode models and performs the original electrical solve.
    // No mutable solve output or perturbation is shared between trials.
    internal sealed class MixedThermalElectricalPlan
    {
        private readonly PassiveNetwork _physical;
        private readonly LabElement[] _elements;
        private readonly DiodeElement[] _diodes;
        private readonly IReadOnlyList<MixedThermalNode> _nodes;
        private readonly int[] _resistorPositions;
        private readonly int[] _resistorNodeRows;
        private readonly int[] _diodeNodeRows;
        private readonly Dictionary<ComponentInstanceId, int> _diodePositions;

        internal MixedThermalElectricalPlan(PassiveNetwork physical, IList<DiodeElement> diodes,
            IReadOnlyList<MixedThermalNode> nodes)
        {
            _physical = physical;
            _nodes = nodes;
            _elements = new List<LabElement>(physical.Elements).ToArray();
            _diodes = new List<DiodeElement>(diodes).ToArray();
            foreach(var diode in _diodes) if(diode.Model.Extension!=null)
                throw new ArgumentException("Optically driven junctions require an optical-energy thermal ledger; mixed heat model refused.");
            var nodeIndex = new Dictionary<ComponentInstanceId, int>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
                nodeIndex.Add(nodes[i].Component, i);
            var primitiveIndex = new Dictionary<ComponentInstanceId, int>(_elements.Length);
            for (int i = 0; i < _elements.Length; i++)
                if (!primitiveIndex.TryAdd(_elements[i].Owner, i))
                    throw new ArgumentException("Duplicate local thermal primitive.");
            _resistorPositions = new int[physical.ThermalBindings.Count];
            _resistorNodeRows = new int[_resistorPositions.Length];
            for (int i = 0; i < _resistorPositions.Length; i++)
            {
                var binding = physical.ThermalBindings[i];
                int position;
                if (!primitiveIndex.TryGetValue(binding.Primitive, out position))
                    throw new ArgumentException("Missing local thermal resistor primitive.");
                _resistorPositions[i] = position;
                _resistorNodeRows[i] = nodeIndex[binding.Owner];
            }
            _diodeNodeRows = new int[_diodes.Length];
            _diodePositions = new Dictionary<ComponentInstanceId, int>(_diodes.Length);
            for (int i = 0; i < _diodes.Length; i++)
            {
                _diodeNodeRows[i] = nodeIndex[_diodes[i].Owner];
                _diodePositions.Add(_diodes[i].Owner, i);
            }
        }
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Local thermal linearization exceeds finite arithmetic.");
            return value;
        }
        internal List<double> Evaluate(double[] temperature, CancellationToken token, out double residual)
        {
            token.ThrowIfCancellationRequested();
            if (temperature == null || temperature.Length != _nodes.Count)
                throw new ArgumentException("Local thermal trial requires one temperature per configured node.");
            for (int i = 0; i < _nodes.Count; i++)
                if (temperature[i] < _nodes[i].MinimumKelvin || temperature[i] > _nodes[i].MaximumKelvin)
                    throw new ArgumentException("Thermal derivative perturbation left explicit validity interval.");
            var elements = new List<LabElement>(_elements);
            for (int i = 0; i < _resistorPositions.Length; i++)
            {
                int position = _resistorPositions[i];
                var e = elements[position];
                elements[position] = new LabElement(e.Owner, e.Kind, e.NetA, e.NetB,
                    _physical.ThermalBindings[i].AtTemperature(temperature[_resistorNodeRows[i]] - 273.15));
            }
            var diodes = new List<DiodeElement>(_diodes.Length);
            for (int i = 0; i < _diodes.Length; i++)
            {
                var diode = _diodes[i];
                var model = diode.Model;
                diodes.Add(new DiodeElement(diode.Owner, diode.Anode, diode.Cathode,
                    new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance,
                        temperature[_diodeNodeRows[i]], model.ReferenceTemperatureKelvin,model.Extension)));
            }
            var solved = BiasedAcCircuit.Create(_physical.Graph, elements, diodes, _physical.StorageBindings, true);
            residual = solved.BiasResidual;
            var powers = new double[_nodes.Count];
            for (int i = 0; i < _resistorPositions.Length; i++)
            {
                var element = elements[_resistorPositions[i]];
                double voltage = TransientSolver.ElementVoltage(solved.OperatingPoint.System, solved.OperatingPoint.X, element);
                powers[_resistorNodeRows[i]] = Finite(voltage * (voltage / element.Primary.Typ));
            }
            foreach (var bias in solved.Diodes)
            {
                int position = _diodePositions[bias.Component];
                var diode = diodes[position];
                double junction = Finite(bias.Voltage - bias.Current * (diode.Model.SeriesResistance?.Typ ?? 0));
                diode.Model.CheckValidity(junction);
                if (diode.Model.CriticalVoltage <= 0 || junction > diode.Model.CriticalVoltage)
                    throw new ArgumentException("Thermal derivative refuses diode numerical vcrit continuation.");
                powers[_diodeNodeRows[position]] = Finite(bias.Voltage * bias.Current);
            }
            foreach (double power in powers)
                if (power < 0)
                    throw new ArgumentException("Thermal derivative does not model negative/photoactive dissipation.");
            token.ThrowIfCancellationRequested();
            return new List<double>(powers);
        }
    }
}
