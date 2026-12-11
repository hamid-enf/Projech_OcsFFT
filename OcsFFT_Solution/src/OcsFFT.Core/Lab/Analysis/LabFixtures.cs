// =====================================================================
// ENF OcsFFT — Core / Lab / Analysis / LabFixtures.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 9: the fixtures the laboratory opens on.
//
// These live in Core, not in the window, for one reason: the window and the
// self-test must load the SAME circuit. A fixture written twice is two
// circuits that agree until someone edits one, and the symptom is a window
// that opens on a net the tests have never seen.
//
// What is Core's business: nets, components, pins, connectivity, element
// values. What is NOT: where the parts sit on the table. A coordinate is
// never connectivity (CircuitGraph.cs, PinDefinition's comment says so
// explicitly), so geometry stays in the view.
//
// Handbook: §15, §28.
// =====================================================================

using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>A circuit ready to solve, with the names the view needs.</summary>
    public sealed class LabFixture
    {
        public CircuitGraph Graph { get; private set; }
        public List<LabElement> Elements { get; private set; }
        public List<DiodeElement> Diodes { get; private set; }

        /// <summary>The net the probe is attached to, and its reference.</summary>
        public NetId Measured { get; private set; }
        public NetId Reference { get; private set; }
        public NetId Supply { get; private set; }
        public ComponentInstanceId Source { get; private set; }
        public string Title { get; private set; }
        public string Description { get; private set; }

        public LabFixture(CircuitGraph graph, List<LabElement> elements,
                          List<DiodeElement> diodes, NetId measured, NetId reference,
                          NetId supply, ComponentInstanceId source,
                          string title, string description)
        {
            Graph = graph;
            Elements = elements;
            Diodes = diodes;
            Measured = measured;
            Reference = reference;
            Supply = supply;
            Source = source;
            Title = title;
            Description = description;
        }
    }

    /// <summary>The circuits the laboratory can open on. Each is real: the
    /// values are those of a part a person can buy, and the topology is the
    /// one the handbook's chapter on it uses.</summary>
    public static class LabFixtures
    {
        public static readonly NetId Vin = new NetId("vin");
        public static readonly NetId Mid = new NetId("mid");
        public static readonly NetId Gnd = new NetId("gnd");

        /// <summary>
        /// 10 V source → 1 kΩ → mid → 100 nF → ground. τ = 100 µs, so the
        /// transient view has a step it can show in a millisecond and the AC
        /// view has a corner at 1.59 kHz. Used by steps 4, 8 and 9 alike.
        /// </summary>
        public static LabFixture RcDivider()
        {
            var graph = new CircuitGraph();
            graph.AddNet(Gnd, true);
            graph.AddNet(Vin, false);
            graph.AddNet(Mid, false);

            var prov = new Provenance(SourceKind.UserDefined, "laboratory fixture");
            var v1 = new ComponentInstanceId("v1");
            var r1 = new ComponentInstanceId("r1");
            var c1 = new ComponentInstanceId("c1");

            graph.AddComponent(v1, new ComponentDefinitionId("source.dc.ideal"), "V1");
            graph.SetPins(v1, new[]
            {
                new PinDefinition("pos", PinElectricalType.Output, 1),
                new PinDefinition("neg", PinElectricalType.PowerInput, 2)
            });

            graph.AddComponent(r1, new ComponentDefinitionId("resistor.metal-film"), "R1");
            graph.SetPins(r1, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });

            graph.AddComponent(c1, new ComponentDefinitionId("capacitor.ceramic.x7r"), "C1");
            graph.SetPins(c1, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });

            graph.Connect(PinId.Of(v1, "pos"), Vin);
            graph.Connect(PinId.Of(v1, "neg"), Gnd);
            graph.Connect(PinId.Of(r1, "1"), Vin);
            graph.Connect(PinId.Of(r1, "2"), Mid);
            graph.Connect(PinId.Of(c1, "1"), Mid);
            graph.Connect(PinId.Of(c1, "2"), Gnd);

            var elements = new List<LabElement>
            {
                new LabElement(v1, ElementKind.VoltageSource, Vin, Gnd, null,
                    ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(r1, ElementKind.Resistor, Vin, Mid,
                    ParameterSpec.Exact("R", "ohm", 1e3, prov)),
                new LabElement(c1, ElementKind.Capacitor, Mid, Gnd,
                    ParameterSpec.Exact("C", "F", 100e-9, prov))
            };

            return new LabFixture(graph, elements, new List<DiodeElement>(),
                Mid, Gnd, Vin, v1,
                "RC divider",
                "10 V → 1 kΩ → 100 nF. τ = 100 µs; corner at 1.59 kHz.");
        }
    }
}
