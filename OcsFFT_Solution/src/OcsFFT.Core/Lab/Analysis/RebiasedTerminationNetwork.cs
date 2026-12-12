using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class RebiasedTerminationNetwork
    {
        internal CircuitGraph Graph = new CircuitGraph();
        internal List<LabElement> Elements;
        internal ComponentInstanceId Drive;
        internal NetId SourceResistorStart;
        internal NetId SourceResistorStop;
        internal NetId LoadResistorStart;
        internal NetId LoadResistorStop;
        private readonly HashSet<string> _names = new HashSet<string>(StringComparer.Ordinal);
        private int _serial;
        private string Name(string role)
        {
            string value;
            do
            {
                value = "$rebias." + role + "." + (++_serial);
            }
            while (!_names.Add(value));
            return value;
        }
        private NetId Node(string role)
        {
            var id = new NetId(Name(role));
            Graph.AddNet(id, false);
            return id;
        }
        private static ParameterSpec Parameter(string name, string unit, double value)
        {
            return ParameterSpec.Exact(name, unit, value, new Provenance(SourceKind.UserDefined,
                "Explicit ideal analysis-only source/load termination; not manufacturer calibrated or persisted scene geometry"));
        }
        private void Passive(ElementKind kind, NetId start, NetId stop, double value, string unit)
        {
            Elements.Add(new LabElement(new ComponentInstanceId(Name("part")), kind, start, stop,
                Parameter("termination", unit, value)));
        }
        private void Chain(TwoPortTermination model, NetId start, NetId stop, bool source)
        {
            NetId afterResistance = model.SeriesInductanceHenries > 0 || model.SeriesCapacitanceFarads > 0
                ? Node("afterR") : stop;
            Passive(ElementKind.Resistor, start, afterResistance, model.ResistanceOhms, "ohm");
            if (source)
            {
                SourceResistorStart = start;
                SourceResistorStop = afterResistance;
            }
            else
            {
                LoadResistorStart = start;
                LoadResistorStop = afterResistance;
            }
            var current = afterResistance;
            if (model.SeriesInductanceHenries > 0)
            {
                var afterInductor = model.SeriesCapacitanceFarads > 0 ? Node("afterL") : stop;
                Passive(ElementKind.Inductor, current, afterInductor, model.SeriesInductanceHenries, "H");
                current = afterInductor;
            }
            if (model.SeriesCapacitanceFarads > 0)
                Passive(ElementKind.Capacitor, current, stop, model.SeriesCapacitanceFarads, "F");
        }
        internal static RebiasedTerminationNetwork Capture(CircuitGraph graph, IList<LabElement> elements,
            ValueMap values, IList<DiodeElement> diodes, AcPort input, AcPort output,
            TwoPortTermination source, TwoPortTermination load, double sourceDc)
        {
            if (graph == null || elements == null || values == null || input == null || output == null ||
                source == null || load == null || !double.IsFinite(sourceDc) || Math.Abs(sourceDc) > 1e6)
                throw new ArgumentException("Rebiased terminations require a circuit, ports, models and finite source DC within +/-1e6 V.");
            if (graph.Nets.Count > 8192 || elements.Count > 8192 || diodes != null && diodes.Count > 64)
                throw new ArgumentException("Rebiased termination capture exceeds topology limits.");
            var result = new RebiasedTerminationNetwork { Elements = new List<LabElement>(elements) };
            foreach (var net in graph.Nets)
            {
                result.Graph.AddNet(net.Id, net.IsGround);
                result._names.Add(net.Id.Value);
            }
            foreach (var element in elements)
            {
                if (element == null)
                    throw new ArgumentException("Null primitive in rebiased termination capture.");
                result._names.Add(element.Owner.Value);
            }
            if (diodes != null)
                foreach (var diode in diodes)
                {
                    if (diode == null)
                        throw new ArgumentException("Null diode in rebiased termination capture.");
                    result._names.Add(diode.Owner.Value);
                }
            foreach (var id in values.Ids)
                result._names.Add(id.Value);
            foreach (var net in new[] { input.Positive, input.Negative, output.Positive, output.Negative })
                if (result.Graph.Net(net) == null)
                    throw new ArgumentException("Termination port terminal is not a declared circuit net: " + net);
            var internalSource = result.Node("source");
            result.Drive = new ComponentInstanceId(result.Name("drive"));
            result.Elements.Add(new LabElement(result.Drive, ElementKind.VoltageSource, internalSource,
                input.Negative, null, Parameter("Thevenin DC", "V", sourceDc)));
            result.Chain(source, internalSource, input.Positive, true);
            result.Chain(load, output.Positive, output.Negative, false);
            return result;
        }
    }
}
