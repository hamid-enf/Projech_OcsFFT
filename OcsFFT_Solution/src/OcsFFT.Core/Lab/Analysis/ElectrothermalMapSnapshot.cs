using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class ElectrothermalMapSnapshot
    {
        internal CircuitGraph Graph { get; private set; }
        internal List<LabElement> Elements { get; private set; }
        internal ValueMap Values { get; private set; }
        internal List<DiodeElement> Diodes { get; private set; }
        internal IReadOnlyList<DiodeThermalSpecification> Specifications { get; private set; }
        internal IReadOnlyList<ThermalConductanceLink> Links { get; private set; }
        internal IReadOnlyList<ThermalSurfaceBoundary> Surfaces { get; private set; }
        internal static ElectrothermalMapSnapshot Create(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications,
            IReadOnlyList<ThermalConductanceLink> links, IReadOnlyList<ThermalSurfaceBoundary> surfaces)
        {
            var graphCopy = new CircuitGraph();
            foreach (var net in graph.Nets)
                graphCopy.AddNet(net.Id, net.IsGround);
            var elements = new List<LabElement>(primitives.Count);
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var element in primitives)
            {
                if (element == null || !owners.Add(element.Owner))
                    throw new ArgumentException("Operating-map snapshot has null/duplicate electrical primitive.");
                if (graphCopy.Net(element.NetA) == null || graphCopy.Net(element.NetB) == null)
                    throw new ArgumentException("Operating-map primitive refers to undeclared terminal net.");
                elements.Add(new LabElement(element.Owner, element.Kind, element.NetA, element.NetB,
                    element.Primary, element.Source, element.SeriesResistance));
            }
            var diodeCopy = new List<DiodeElement>(diodes.Count);
            var diodeOwners = new HashSet<ComponentInstanceId>();
            foreach (var diode in diodes)
            {
                if (diode == null || !owners.Add(diode.Owner))
                    throw new ArgumentException("Operating-map snapshot has null/duplicate diode or colliding primitive identity.");
                if (graphCopy.Net(diode.Anode) == null || graphCopy.Net(diode.Cathode) == null)
                    throw new ArgumentException("Operating-map diode refers to undeclared terminal net.");
                // Parameters are shared read-only by this analysis; no ValidWithin calls
                // may be made on originals. Temperature lives in a fresh diode model.
                diodeOwners.Add(diode.Owner);
                var model = diode.Model;
                diodeCopy.Add(new DiodeElement(diode.Owner, diode.Anode, diode.Cathode,
                    new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance,
                        model.TemperatureKelvin, model.ReferenceTemperatureKelvin,model.Extension)));
            }
            var valueCopy = new ValueMap();
            foreach (var id in values.Ids)
            {
                PartValue value;
                if (!values.TryGet(id, out value))
                    throw new ArgumentException("Operating-map values changed during snapshot.");
                valueCopy.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive, value.SourceDefinition, value.Junction, value.Magnetic, value.Potentiometer));
            }
            var specCopy = new List<DiodeThermalSpecification>(specifications.Count);
            var specified = new HashSet<ComponentInstanceId>();
            foreach (var spec in specifications)
            {
                if (spec == null || !specified.Add(spec.Component))
                    throw new ArgumentException("Operating-map snapshot has null/duplicate diode thermal specification.");
                if (!diodeOwners.Contains(spec.Component))
                    throw new ArgumentException("Operating-map thermal specification names an absent diode.");
                specCopy.Add(new DiodeThermalSpecification(spec.Component, spec.KelvinPerWatt,
                    spec.MinimumKelvin, spec.MaximumKelvin, spec.Basis));
            }
            if (specified.Count != diodeCopy.Count)
                throw new ArgumentException("Operating-map snapshot needs exactly one thermal specification per diode.");
            var linkCopy = new List<ThermalConductanceLink>();
            if (links != null)
                foreach (var link in links)
                {
                    if (link == null)
                        throw new ArgumentException("Null operating-map thermal link.");
                    linkCopy.Add(link);
                }
            var surfaceCopy = new List<ThermalSurfaceBoundary>();
            if (surfaces != null)
                foreach (var surface in surfaces)
                {
                    if (surface == null)
                        throw new ArgumentException("Null operating-map surface boundary.");
                    surfaceCopy.Add(surface);
                }
            return new ElectrothermalMapSnapshot
            {
                Graph = graphCopy,
                Elements = elements,
                Values = valueCopy,
                Diodes = diodeCopy,
                Specifications = specCopy.AsReadOnly(),
                Links = linkCopy.AsReadOnly(),
                Surfaces = surfaceCopy.AsReadOnly()
            };
        }
    }
}
