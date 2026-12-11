// =====================================================================
// ENF OcsFFT — Core / SelfTest/LabMeasurementTargetTests.cs
// ---------------------------------------------------------------------
// R297: WHICH NET DO YOU MEASURE?
//
// The window hardcoded the fixture's net names -- "mid", "vin", "gnd" -- in
// five places. That was invisible while the window could only ever hold the
// built-in RC divider, and it is wrong the moment a project can be opened:
// the loaded circuit may not contain a net called "mid", and every analysis
// would then refuse with a message about assembly, which reads like a solver
// bug and is really a naming bug in the view.
//
// This file tests the RULE that replaces the hardcoding, on circuits that are
// not the fixture, so the rule cannot be satisfied by the fixture's names.
//
// The rule, in one sentence: ground is found by its FLAG, the supply is found
// from the source's own net, and the measured net is the busiest remaining
// net -- because that is the one with a part on every side of it.
//
// Handbook: §15, §22.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LabMeasurementTargetTests
    {
        public static void Run()
        {
            GroundIsFoundByItsFlagNotItsName();
            TheSupplyIsFoundFromTheSourceNotFromAName();
            TheMeasuredNetIsTheBusiestRemainingOne();
            AMisnamedCircuitStillMeasures();
        }

        /// <summary>
        /// Reproduces the window's rule exactly. Kept here as a function rather
        /// than copy-pasted per test, because the interesting defect is the
        /// rule and not the four circuits it runs on.
        /// </summary>
        private sealed class Target
        {
            public NetId Ground = default(NetId);
            public NetId Supply = default(NetId);
            public NetId Measured = default(NetId);

            public static Target Resolve(CircuitGraph graph, IList<LabElement> elements)
            {
                var t = new Target();
                for (int i = 0; i < graph.Nets.Count; i++)
                    if (graph.Nets[i].IsGround) { t.Ground = graph.Nets[i].Id; break; }

                for (int i = 0; i < elements.Count; i++)
                {
                    if (elements[i].Kind == ElementKind.VoltageSource)
                    {
                        t.Supply = elements[i].NetA;
                        break;
                    }
                }

                int best = -1;
                for (int i = 0; i < graph.Nets.Count; i++)
                {
                    Net net = graph.Nets[i];
                    if (net.IsGround) continue;
                    if (!t.Supply.IsEmpty && net.Id.Equals(t.Supply)) continue;
                    if (net.Pins.Count > best) { best = net.Pins.Count; t.Measured = net.Id; }
                }
                return t;
            }
        }

        /// <summary>A circuit whose ground is called "0" and whose joints are
        /// called nothing in particular. If any code path knew the name "gnd"
        /// this is the fixture that exposes it.</summary>
        private static LabFixture OddNames(out LabEditor2 editor)
        {
            var graph = new CircuitGraph();
            var zero = new NetId("0");
            var plus = new NetId("plus");
            var joint = new NetId("j");
            graph.AddNet(zero, true);
            graph.AddNet(plus, false);
            graph.AddNet(joint, false);

            var prov = new Provenance(SourceKind.UserDefined, "target test");
            var src = new ComponentInstanceId("bat1");
            var r1 = new ComponentInstanceId("res1");
            var r2 = new ComponentInstanceId("res2");

            Pins(graph, src, "battery.li-ion", "BT1");
            Pins(graph, r1, "resistor.metal-film", "R1");
            Pins(graph, r2, "resistor.metal-film", "R2");

            graph.Connect(PinId.Of(src, "1"), plus);
            graph.Connect(PinId.Of(src, "2"), zero);
            graph.Connect(PinId.Of(r1, "1"), plus);
            graph.Connect(PinId.Of(r1, "2"), joint);
            graph.Connect(PinId.Of(r2, "1"), joint);
            graph.Connect(PinId.Of(r2, "2"), zero);

            editor = new LabEditor2();
            return new LabFixture(graph, new List<LabElement>
            {
                new LabElement(src, ElementKind.VoltageSource, plus, zero, null,
                    ParameterSpec.Exact("V", "V", 9.0, prov)),
                new LabElement(r1, ElementKind.Resistor, plus, joint,
                    ParameterSpec.Exact("R", "ohm", 1e3, prov)),
                new LabElement(r2, ElementKind.Resistor, joint, zero,
                    ParameterSpec.Exact("R", "ohm", 1e3, prov))
            }, new List<DiodeElement>(), joint, zero, plus, src, "battery divider", "9 V, 1k/1k");
        }

        /// <summary>Placeholder so the helper's shape reads like the others;
        /// nothing in this file needs an editor.</summary>
        private sealed class LabEditor2 { }

        private static void Pins(CircuitGraph graph, ComponentInstanceId id,
                                 string definition, string reference)
        {
            graph.AddComponent(id, new ComponentDefinitionId(definition), reference);
            graph.SetPins(id, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });
        }

        private static void GroundIsFoundByItsFlagNotItsName()
        {
            LabEditor2 unused;
            LabFixture fixture = OddNames(out unused);
            Target t = Target.Resolve(fixture.Graph, fixture.Elements);

            SelfTestHost.CheckEqual(new NetId("0"), t.Ground,
                "target: a ground called '0' is found by its flag, not by the "
                + "name 'gnd'");
            SelfTestHost.Check(!t.Ground.IsEmpty,
                "target: the ground is never left empty when one is declared");
        }

        private static void TheSupplyIsFoundFromTheSourceNotFromAName()
        {
            LabEditor2 unused;
            LabFixture fixture = OddNames(out unused);
            Target t = Target.Resolve(fixture.Graph, fixture.Elements);

            SelfTestHost.CheckEqual(new NetId("plus"), t.Supply,
                "target: the supply is the source's own first net, whatever it "
                + "is called");
            SelfTestHost.Check(t.Measured.Equals(new NetId("plus")) == false,
                "target: the supply is never chosen as the measured net");
        }

        /// <summary>
        /// "plus" has 2 pins, "j" has 2 pins, and the tie is broken by the
        /// first-found rule -- but the point of the assertion is the
        /// EXCLUSION: however the tie breaks, the answer is never the supply
        /// and never ground, because measuring either of those is measuring
        /// the stimulus and calling it a response.
        /// </summary>
        private static void TheMeasuredNetIsTheBusiestRemainingOne()
        {
            LabEditor2 unused;
            LabFixture fixture = OddNames(out unused);
            Target t = Target.Resolve(fixture.Graph, fixture.Elements);

            SelfTestHost.Check(!t.Measured.IsEmpty,
                "target: a measured net is chosen, not left empty");
            SelfTestHost.Check(!t.Measured.Equals(t.Ground),
                "target: the measured net is not ground");
            SelfTestHost.Check(!t.Measured.Equals(t.Supply),
                "target: the measured net is not the supply");

            // Ground is 0 V and the supply is 9 V, so measuring the joint must
            // give 4.5 V. That is the independent check that the chosen net is
            // the one the answer appears on.
            OperatingPointResult op = DcAnalysis.OperatingPoint(
                fixture.Graph, fixture.Elements, fixture.Diodes);
            SelfTestHost.Check(op.Ok, "target: the oddly named circuit solves");
            if (!op.Ok) return;
            SelfTestHost.CheckEqual(4.5, op.VoltsAt(t.Measured),
                "target: the chosen net is the divider's midpoint, at 4.5 V");
        }

        /// <summary>
        /// The FORBIDDEN check: a circuit that has no net with either of the
        /// fixture's names at all must still produce a target. This is the
        /// exact case that failed when the names were hardcoded.
        /// </summary>
        private static void AMisnamedCircuitStillMeasures()
        {
            LabEditor2 unused;
            LabFixture fixture = OddNames(out unused);

            // None of the fixture's three names exists here.
            SelfTestHost.Check(fixture.Graph.Net(new NetId("mid")) == null,
                "target: this circuit has no net called 'mid'");
            SelfTestHost.Check(fixture.Graph.Net(new NetId("gnd")) == null,
                "target: this circuit has no net called 'gnd'");
            SelfTestHost.Check(fixture.Graph.Net(new NetId("vin")) == null,
                "target: this circuit has no net called 'vin'");

            Target t = Target.Resolve(fixture.Graph, fixture.Elements);
            SelfTestHost.Check(!t.Measured.IsEmpty && !t.Ground.IsEmpty,
                "target: the rule produces a target on a circuit with none of "
                + "the names the old code assumed, which is the bug it replaces");
        }
    }
}
