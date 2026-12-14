using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class ElectrothermalMapCircuit
    {
        internal PassiveNetwork Physical { get; private set; }
        internal List<LabElement> Elements { get; private set; }
        internal List<DiodeElement> Diodes { get; private set; }
        internal BiasedAcCircuit Bias { get; private set; }
        internal IReadOnlyList<double> Powers { get; private set; }
        internal IReadOnlyList<double> Voltages { get; private set; }
        internal IReadOnlyList<double> Currents { get; private set; }
        internal IReadOnlyList<double?> Resistances { get; private set; }
        internal IReadOnlyList<double?> Conductances { get; private set; }
        internal static double Finite(double value, string quantity)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Operating-map " + quantity + " exceeds finite numerical support.");
            return value;
        }
        internal static double Magnitude(double real, double imaginary)
        {
            double scale = Math.Max(Math.Abs(real), Math.Abs(imaginary));
            if (scale == 0)
                return 0;
            double a = real / scale;
            double b = imaginary / scale;
            return Finite(scale * Math.Sqrt(a * a + b * b), "complex magnitude");
        }
        internal static List<LabElement> OverrideSource(IList<LabElement> primitives,
            ComponentInstanceId source, double value, string unit)
        {
            var result = new List<LabElement>();
            int found = 0;
            foreach (var element in primitives)
            {
                if (element == null)
                    throw new ArgumentException("Map circuit contains a null primitive.");
                if (element.Owner != source)
                {
                    result.Add(element);
                    continue;
                }
                found++;
                if (element.Kind != ElementKind.VoltageSource && element.Kind != ElementKind.CurrentSource)
                    throw new ArgumentException("Selected map source is not an independent voltage/current source.");
                if (unit != (element.Kind == ElementKind.VoltageSource ? "V" : "A"))
                    throw new ArgumentException("Map bias-axis unit does not match selected source kind.");
                if (element.Source.Validity != null && !element.Source.Validity.Contains(value))
                    throw new ArgumentException("Map bias value is outside selected source's declared value validity.");
                var parameter = ParameterSpec.Exact(element.Source.Name, element.Source.Unit, value,
                    new Provenance(SourceKind.UserDefined, "Analysis-only operating-map DC override; original source unchanged"));
                parameter.Validity = element.Source.Validity;
                if (element.Source.FrequencyValidity != null)
                    parameter.ValidWithinFrequency(element.Source.FrequencyValidity.Min ?? 0, element.Source.FrequencyValidity.Max ?? double.MaxValue);
                result.Add(new LabElement(element.Owner, element.Kind, element.NetA, element.NetB,
                    element.Primary, parameter, element.SeriesResistance));
            }
            if (found != 1)
                throw new ArgumentException("Map source must identify exactly one unexpanded independent source.");
            return result;
        }
        internal static ValueMap OverrideValues(ValueMap original, ComponentInstanceId source,
            IList<LabElement> elements)
        {
            var result = new ValueMap();
            foreach (var id in original.Ids)
            {
                PartValue value;
                if (!original.TryGet(id, out value))
                    throw new ArgumentException("Value-map enumeration changed during operating-map snapshot.");
                if (id == source)
                {
                    LabElement changed = null;
                    foreach (var element in elements)
                        if (element.Owner == source)
                            changed = element;
                    if (changed == null)
                        throw new ArgumentException("Missing selected map source snapshot.");
                    result.Set(id, new PartValue(value.Primary, changed.Source, value.SeriesResistance, value.Passive));
                }
                else
                {
                    result.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive, value.SourceDefinition, value.Junction, value.Magnetic, value.Potentiometer));
                }
            }
            return result;
        }
        internal static ElectrothermalMapCircuit AtTemperatures(PassiveNetwork physical,
            IList<DiodeElement> originals, IReadOnlyList<MixedThermalNode> nodes,
            IReadOnlyList<double> temperatures, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (temperatures.Count != nodes.Count)
                throw new ArgumentException("Map temperature snapshot does not cover every mixed thermal node.");
            var index = new Dictionary<ComponentInstanceId, int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                double t = temperatures[i];
                if (!double.IsFinite(t) || t < nodes[i].MinimumKelvin || t > nodes[i].MaximumKelvin)
                    throw new ArgumentException("Map temperature is outside owner validity: " + nodes[i].Component);
                index.Add(nodes[i].Component, i);
            }
            var elements = new List<LabElement>(physical.Elements);
            var primitiveIndex = new Dictionary<ComponentInstanceId, int>(elements.Count);
            for (int i = 0; i < elements.Count; i++)
                if (!primitiveIndex.TryAdd(elements[i].Owner, i))
                    throw new ArgumentException("Ambiguous thermal primitive in operating map.");
            foreach (var binding in physical.ThermalBindings)
            {
                int match;
                if (!primitiveIndex.TryGetValue(binding.Primitive, out match) || !index.ContainsKey(binding.Owner))
                    throw new ArgumentException("Thermal resistor identity missing from operating-map temperature snapshot.");
                var old = elements[match];
                if (old.Kind != ElementKind.Resistor)
                    throw new ArgumentException("Nonresistive thermal primitive in operating map.");
                var resistance = binding.AtTemperature(temperatures[index[binding.Owner]] - 273.15);
                elements[match] = new LabElement(old.Owner, old.Kind, old.NetA, old.NetB, resistance);
            }
            var diodes = new List<DiodeElement>();
            foreach (var diode in originals)
            {
                if (!index.ContainsKey(diode.Owner))
                    throw new ArgumentException("Diode missing from operating-map temperature snapshot.");
                double t = temperatures[index[diode.Owner]];
                var model = diode.Model;
            if(model.Extension!=null) throw new ArgumentException("This thermal analysis has forward-PN derivative/heat assumptions; extended junction requires a separate thermal model.");
                var heated = new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance,
                    t, model.ReferenceTemperatureKelvin,model.Extension);
                double saturation = heated.SaturationCurrentAt(t);
                if (!double.IsFinite(saturation) || saturation <= 0)
                    throw new ArgumentException("Map diode temperature scaling exceeds numerical support.");
                diodes.Add(new DiodeElement(diode.Owner, diode.Anode, diode.Cathode, heated));
            }
            var bias = BiasedAcCircuit.Create(physical.Graph, elements, diodes, physical.StorageBindings, true);
            var powers = new double[nodes.Count];
            var voltages = new double[nodes.Count];
            var currents = new double[nodes.Count];
            var resistances = new double?[nodes.Count];
            var conductances = new double?[nodes.Count];
            foreach (var binding in physical.ThermalBindings)
            {
                var element = elements[primitiveIndex[binding.Primitive]];
                int i = index[binding.Owner];
                double voltage = TransientSolver.ElementVoltage(bias.OperatingPoint.System, bias.OperatingPoint.X, element);
                double current = Finite(voltage / element.Primary.Typ, "resistor current");
                voltages[i] = Finite(voltage, "resistor voltage");
                currents[i] = current;
                powers[i] = Finite(voltage * current, "resistor dissipation");
                resistances[i] = element.Primary.Typ;
            }
            var diodeIndex = new Dictionary<ComponentInstanceId, DiodeElement>(diodes.Count);
            foreach (var diode in diodes)
                diodeIndex.Add(diode.Owner, diode);
            foreach (var readback in bias.Diodes)
            {
                int i = index[readback.Component];
                var diode = diodeIndex[readback.Component];
                double junction = Finite(readback.Voltage - readback.Current * (diode.Model.SeriesResistance?.Typ ?? 0), "junction voltage");
                diode.Model.CheckValidity(junction);
                if (diode.Model.CriticalVoltage <= 0 || junction > diode.Model.CriticalVoltage)
                    throw new ArgumentException("Map refuses diode vcrit numerical continuation as physical bias.");
                voltages[i] = Finite(readback.Voltage, "diode voltage");
                currents[i] = Finite(readback.Current, "diode current");
                conductances[i] = Finite(readback.Conductance, "diode conductance");
                powers[i] = Finite(readback.Voltage * readback.Current, "diode dissipation");
            }
            foreach (double power in powers)
                if (power < 0)
                    throw new ArgumentException("Operating-map heat model does not support active/photoactive negative dissipation.");
            token.ThrowIfCancellationRequested();
            return new ElectrothermalMapCircuit
            {
                Physical = physical,
                Elements = elements,
                Diodes = diodes,
                Bias = bias,
                Powers = Array.AsReadOnly(powers),
                Voltages = Array.AsReadOnly(voltages),
                Currents = Array.AsReadOnly(currents),
                Resistances = Array.AsReadOnly(resistances),
                Conductances = Array.AsReadOnly(conductances)
            };
        }
        internal double Reproduce(MixedElectrothermalReport equilibrium)
        {
            double maximum = 0;
            for (int i = 0; i < equilibrium.Nodes.Count; i++)
            {
                var row = equilibrium.FinalRows[i];
                if (row.Component != equilibrium.Nodes[i].Component)
                    throw new ArgumentException("Equilibrium owner order is inconsistent.");
                double scale = Math.Max(Math.Abs(Powers[i]), Math.Abs(row.PowerWatts));
                double error = scale == 0 ? 0 : Math.Abs(Powers[i] - row.PowerWatts) / scale;
                maximum = Math.Max(maximum, error);
                if (error > 1e-8)
                    throw new ArgumentException("Frozen mixed temperatures did not reproduce accepted electrical dissipation.");
                double vScale = Math.Max(1e-12, Math.Max(Math.Abs(Voltages[i]), Math.Abs(row.Voltage)));
                double iScale = Math.Max(1e-15, Math.Max(Math.Abs(Currents[i]), Math.Abs(row.Current)));
                double voltageError = Math.Abs(Voltages[i] - row.Voltage) / vScale;
                double currentError = Math.Abs(Currents[i] - row.Current) / iScale;
                if (voltageError > 1e-8 || currentError > 1e-8)
                    throw new ArgumentException("Frozen mixed temperatures did not reproduce accepted terminal voltage/current.");
                maximum = Math.Max(maximum, Math.Max(voltageError, currentError));
            }
            return maximum;
        }
    }
}
