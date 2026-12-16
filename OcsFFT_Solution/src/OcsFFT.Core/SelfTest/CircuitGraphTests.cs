// =====================================================================
// ENF OcsFFT — Core / SelfTest / CircuitGraphTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 1: the one-graph invariant, proved.
//
// Architecture Law 1 says there is exactly one source of connectivity and
// a pin belongs to exactly one net. A test that only checks "connect then
// read back" would pass on an implementation with no invariant at all, so
// these cases are written to FAIL on the defects that matter:
//
//   * a pin joining a second net must be REFUSED, not silently re-homed;
//   * a net naming a pin that does not exist must be reported, including
//     the pin name, so a corrupt file cannot poison a simulation;
//   * deleting a component must not leave a dangling pin in any net;
//   * the netlist text must not depend on insertion order, because that is
//     what makes a save/load round-trip assertion mean anything.
//
// Every case is arithmetic or set membership. There is no compiler in the
// agent sandbox, so nothing here may depend on a golden file.
//
// Handbook: §3.3, §15, §24, §28. Architecture Law 1.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitGraphTests
    {
        /// <summary>Builds the smallest useful graph: a source, two resistors
        /// forming a divider, and the middle node. Returns the graph with its
        /// parts reachable by name through Component().</summary>
        private static CircuitGraph BuildDivider()
        {
            var g = new CircuitGraph();

            ComponentInstance v1 = g.AddComponent(new ComponentInstanceId("v1"),
                new ComponentDefinitionId("source.dc.ideal"), "V1");
            g.SetPins(v1.Id, new[]
            {
                new PinDefinition("pos", PinElectricalType.Output, 1),
                new PinDefinition("neg", PinElectricalType.PowerInput, 2)
            });

            ComponentInstance r1 = g.AddComponent(new ComponentInstanceId("r1"),
                new ComponentDefinitionId("resistor.metal-film"), "R1");
            g.SetPins(r1.Id, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });

            ComponentInstance r2 = g.AddComponent(new ComponentInstanceId("r2"),
                new ComponentDefinitionId("resistor.metal-film"), "R2");
            g.SetPins(r2.Id, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });

            Net gnd = g.AddNet(new NetId("gnd"), true);
            Net vin = g.AddNet(new NetId("vin"), false);
            Net mid = g.AddNet(new NetId("mid"), false);

            g.Connect(PinId.Of(v1.Id, "pos"), vin.Id);
            g.Connect(PinId.Of(v1.Id, "neg"), gnd.Id);
            g.Connect(PinId.Of(r1.Id, "1"), vin.Id);
            g.Connect(PinId.Of(r1.Id, "2"), mid.Id);
            g.Connect(PinId.Of(r2.Id, "1"), mid.Id);
            g.Connect(PinId.Of(r2.Id, "2"), gnd.Id);
            return g;
        }

        public static void Run()
        {
            TheSingleNetInvariant();
            SetPinsCannotOrphanConnectedPinIdentities();
            ASecondNetIsRefusedNotSilentlyAccepted();
            ANetNamingAMissingPinIsReportedWithItsName();
            RemovingAComponentLeavesNoDanglingPin();
            TheNetlistDoesNotDependOnInsertionOrder();
            IdsRejectAmbiguousText();
        }

        /// <summary>The positive case: six connections, three nets, and each
        /// net holds exactly the pins the divider says it does.</summary>
        private static void TheSingleNetInvariant()
        {
            CircuitGraph g = BuildDivider();

            SelfTestHost.CheckEqual(3, g.NetCount, "graph: divider has three nets");
            SelfTestHost.CheckEqual(3, g.ComponentCount, "graph: divider has three components");
            SelfTestHost.CheckEqual(6, g.PinConnectionCount, "graph: divider has six pin connections");

            Net mid = g.Net(new NetId("mid"));
            SelfTestHost.CheckEqual(2, mid.Pins.Count, "graph: the middle node joins exactly two pins");
            SelfTestHost.Check(mid.Contains(PinId.Of(new ComponentInstanceId("r1"), "2")),
                "graph: R1.2 is on the middle node");
            SelfTestHost.Check(mid.Contains(PinId.Of(new ComponentInstanceId("r2"), "1")),
                "graph: R2.1 is on the middle node");

            // R1 and R2 must NOT be connected to each other except through mid:
            // the pin-to-net map is the only connection, so a pin's net must
            // be the one it was put on and no other.
            SelfTestHost.CheckEqual(new NetId("mid"),
                g.NetOf(PinId.Of(new ComponentInstanceId("r1"), "2")),
                "graph: R1.2 reports the middle node");
            SelfTestHost.CheckEqual(new NetId("gnd"),
                g.NetOf(PinId.Of(new ComponentInstanceId("r2"), "2")),
                "graph: R2.2 reports ground");

            SelfTestHost.Check(g.IsValid(), "graph: a correct divider has no errors");
            SelfTestHost.CheckEqual(0, g.Validate().Count,
                "graph: a fully connected divider raises no problems at all");
        }

        private static void SetPinsCannotOrphanConnectedPinIdentities()
        {
            CircuitGraph graph = BuildDivider();
            var resistor = new ComponentInstanceId("r1");
            PinId connected = PinId.Of(resistor, "2");
            NetId originalNet = graph.NetOf(connected);

            bool removalRefused = false;
            try
            {
                graph.SetPins(resistor, new[]
                {
                    new PinDefinition("1", PinElectricalType.Passive, 1),
                    new PinDefinition("replacement", PinElectricalType.Passive, 2)
                });
            }
            catch (InvalidOperationException) { removalRefused = true; }

            SelfTestHost.Check(removalRefused,
                "graph: SetPins refuses to remove a connected pin");
            SelfTestHost.Check(graph.Component(resistor).HasPin("2")
                && graph.NetOf(connected) == originalNet
                && graph.Net(originalNet).Contains(connected),
                "graph: a refused SetPins leaves the old pin and both connectivity indexes unchanged");
            SelfTestHost.Check(graph.Validate().Count == 0,
                "graph: refusing a connected-pin replacement preserves graph validity");

            bool typeChangeRefused = false;
            try
            {
                graph.SetPins(resistor, new[]
                {
                    new PinDefinition("1", PinElectricalType.Passive, 1),
                    new PinDefinition("2", PinElectricalType.Output, 2)
                });
            }
            catch (InvalidOperationException) { typeChangeRefused = true; }
            SelfTestHost.Check(typeChangeRefused,
                "graph: SetPins refuses to change the electrical type of a connected pin");

            // Reordering and changing display numbers does not change PinId
            // identity or its electrical type and is therefore safe.
            graph.SetPins(resistor, new[]
            {
                new PinDefinition("2", PinElectricalType.Passive, 20),
                new PinDefinition("1", PinElectricalType.Passive, 10)
            });
            SelfTestHost.Check(graph.NetOf(connected) == originalNet
                && graph.Net(originalNet).Contains(connected)
                && graph.Validate().Count == 0,
                "graph: reordering connected pins preserves their net memberships");

            // Definitions are copied so a caller cannot mutate the graph later
            // by editing an object it passed to SetPins.
            ComponentInstance spare = graph.AddComponent(new ComponentInstanceId("spare"),
                new ComponentDefinitionId("test.part"), "SPARE");
            var external = new PinDefinition("a", PinElectricalType.Passive, 1);
            graph.SetPins(spare.Id, new[] { external });
            external.Name = "changed";
            SelfTestHost.Check(spare.HasPin("a") && !spare.HasPin("changed"),
                "graph: SetPins owns defensive copies of supplied pin definitions");

            bool duplicateRefused = false;
            try
            {
                graph.SetPins(spare.Id, new[]
                {
                    new PinDefinition("a", PinElectricalType.Passive, 1),
                    new PinDefinition("a", PinElectricalType.Passive, 2)
                });
            }
            catch (ArgumentException) { duplicateRefused = true; }
            SelfTestHost.Check(duplicateRefused && spare.Pins.Count == 1 && spare.HasPin("a"),
                "graph: duplicate pin names are refused without partially replacing the pin list");
        }

        /// <summary>
        /// THE case that matters. A pin already on one net must not be quietly
        /// moved to another. If this passed, a drag in the 3D view could rewire
        /// a circuit without the user ever seeing a disconnect, and the undo
        /// stack would be a lie.
        /// </summary>
        private static void ASecondNetIsRefusedNotSilentlyAccepted()
        {
            CircuitGraph g = BuildDivider();
            PinId r12 = PinId.Of(new ComponentInstanceId("r1"), "2");

            // It is on "mid". Asking to put it on "gnd" must throw.
            bool threw = false;
            string message = "";
            try { g.Connect(r12, new NetId("gnd")); }
            catch (InvalidOperationException ex) { threw = true; message = ex.Message; }

            SelfTestHost.Check(threw, "graph: a pin already on a net cannot join a second net");
            // Case-insensitive on purpose: the message opens its remedy
            // sentence with "Disconnect", and a case-sensitive Contains made
            // this assertion fail on a message that was correct. What is being
            // tested is that the remedy is NAMED, not its capitalisation.
            SelfTestHost.Check(
                message.IndexOf("disconnect", StringComparison.OrdinalIgnoreCase) >= 0,
                "graph: the refusal tells the user to disconnect first",
                "message was: " + message);

            // And the invariant survived the refused call: no double membership.
            SelfTestHost.CheckEqual(new NetId("mid"), g.NetOf(r12),
                "graph: the refused connect left the pin on its original net");
            SelfTestHost.CheckEqual(2, g.Net(new NetId("mid")).Pins.Count,
                "graph: the refused connect did not duplicate the pin");
            SelfTestHost.CheckEqual(2, g.Net(new NetId("gnd")).Pins.Count,
                "graph: the refused connect did not leak the pin into ground");

            // Re-connecting to the SAME net is idempotent, not an error: a
            // loader replaying a file may legitimately do it.
            g.Connect(r12, new NetId("mid"));
            SelfTestHost.CheckEqual(2, g.Net(new NetId("mid")).Pins.Count,
                "graph: reconnecting to the same net is idempotent");

            // After an explicit disconnect it may move, and the counts move too.
            SelfTestHost.Check(g.Disconnect(r12), "graph: disconnect reports it did something");
            g.Connect(r12, new NetId("gnd"));
            SelfTestHost.CheckEqual(new NetId("gnd"), g.NetOf(r12),
                "graph: after a disconnect the pin can be re-homed");
            SelfTestHost.CheckEqual(1, g.Net(new NetId("mid")).Pins.Count,
                "graph: the old net lost the pin");
            SelfTestHost.CheckEqual(3, g.Net(new NetId("gnd")).Pins.Count,
                "graph: the new net gained the pin");
        }

        /// <summary>
        /// A net naming a pin that the component does not have is the classic
        /// corrupt-file defect. It must be an ERROR that names BOTH sides, not
        /// a skip and certainly not a silent zero volts later.
        /// </summary>
        private static void ANetNamingAMissingPinIsReportedWithItsName()
        {
            var g = new CircuitGraph();
            ComponentInstance r = g.AddComponent(new ComponentInstanceId("r7"),
                new ComponentDefinitionId("resistor.metal-film"), "R7");
            g.SetPins(r.Id, new[] { new PinDefinition("1", PinElectricalType.Passive, 1) });
            g.AddNet(new NetId("n1"), false);

            // "r7.2" does not exist -- R7 declares only pin "1".
            bool threw = false;
            string message = "";
            try { g.Connect(new PinId("r7.2"), new NetId("n1")); }
            catch (InvalidOperationException ex) { threw = true; message = ex.Message; }

            SelfTestHost.Check(threw, "graph: connecting a pin the component lacks throws");
            // A bare "2" is contained in almost any sentence, so the original
            // assertion passed for the wrong reason. Name the component, quote
            // the offending pin, and state what is actually available -- that
            // last part is the remedy, and it is what makes the error usable.
            SelfTestHost.Check(
                message.IndexOf("r7", StringComparison.OrdinalIgnoreCase) >= 0
                && message.Contains("'2'")
                && message.Contains("it has '1'"),
                "graph: the error names the component, the bad pin, and the pins it does have",
                "message was: " + message);

            // A net naming a component that is not in the graph at all.
            bool threw2 = false;
            try { g.Connect(new PinId("r99.1"), new NetId("n1")); }
            catch (InvalidOperationException) { threw2 = true; }
            SelfTestHost.Check(threw2, "graph: connecting a pin of an unknown component throws");

            // But Validate() must still catch an inconsistency introduced by
            // a path that did not go through Connect() -- simulate a loader
            // that rebuilt Net.Pins directly and got it wrong.
            Net n1 = g.Net(new NetId("n1"));
            n1.Pins.Add(new PinId("r7.2"));
            IReadOnlyList<GraphProblem> problems = g.Validate();
            bool namedMissingPin = false;
            for (int i = 0; i < problems.Count; i++)
            {
                GraphProblem p = problems[i];
                // The detail must name the offending pin in full -- "r7.2",
                // the id the file actually contains -- not just "2", so the
                // user can find the bad line.
                if (string.Equals(p.Severity, "error", StringComparison.Ordinal)
                    && p.Detail.IndexOf("r7.2", StringComparison.OrdinalIgnoreCase) >= 0)
                    namedMissingPin = true;
            }
            SelfTestHost.Check(namedMissingPin,
                "graph: Validate() catches a missing pin injected behind Connect()");
            SelfTestHost.Check(!g.IsValid(), "graph: the injected defect makes the graph invalid");
        }

        /// <summary>A delete must not leave a pin in a net. Otherwise the next
        /// validate reports a dangling reference and the user is told to fix
        /// something they already deleted.</summary>
        private static void RemovingAComponentLeavesNoDanglingPin()
        {
            CircuitGraph g = BuildDivider();
            int before = g.PinConnectionCount;

            g.RemoveComponent(new ComponentInstanceId("r2"));

            SelfTestHost.CheckEqual(2, g.ComponentCount, "graph: removing R2 leaves two components");
            SelfTestHost.CheckEqual(before - 2, g.PinConnectionCount,
                "graph: removing R2 removed exactly its two connections");
            SelfTestHost.CheckEqual(1, g.Net(new NetId("mid")).Pins.Count,
                "graph: the middle node lost R2.1");
            SelfTestHost.CheckEqual(1, g.Net(new NetId("gnd")).Pins.Count,
                "graph: ground lost R2.2");

            IReadOnlyList<GraphProblem> problems = g.Validate();
            bool dangling = false;
            for (int i = 0; i < problems.Count; i++)
                if (problems[i].Detail.Contains("r2.")) dangling = true;
            SelfTestHost.Check(!dangling,
                "graph: after a delete, validate() never mentions the deleted component");

            // Removing something that is not there is a no-op, not a crash.
            g.RemoveComponent(new ComponentInstanceId("r2"));
            SelfTestHost.CheckEqual(2, g.ComponentCount,
                "graph: removing a missing component is a no-op");
        }

        /// <summary>
        /// The netlist text must be identical for two graphs that are
        /// electrically identical but built in a different order. Without this
        /// a save/load round-trip test could pass on text that differs only by
        /// ordering and tell us nothing.
        /// </summary>
        private static void TheNetlistDoesNotDependOnInsertionOrder()
        {
            CircuitGraph a = BuildDivider();

            // Same circuit, every net and connection added in reverse order.
            var b = new CircuitGraph();
            ComponentInstance r2 = b.AddComponent(new ComponentInstanceId("r2"),
                new ComponentDefinitionId("resistor.metal-film"), "R2");
            b.SetPins(r2.Id, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });
            ComponentInstance r1 = b.AddComponent(new ComponentInstanceId("r1"),
                new ComponentDefinitionId("resistor.metal-film"), "R1");
            b.SetPins(r1.Id, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });
            ComponentInstance v1 = b.AddComponent(new ComponentInstanceId("v1"),
                new ComponentDefinitionId("source.dc.ideal"), "V1");
            b.SetPins(v1.Id, new[]
            {
                new PinDefinition("pos", PinElectricalType.Output, 1),
                new PinDefinition("neg", PinElectricalType.PowerInput, 2)
            });

            b.AddNet(new NetId("mid"), false);
            b.AddNet(new NetId("vin"), false);
            b.AddNet(new NetId("gnd"), true);

            b.Connect(PinId.Of(r2.Id, "2"), new NetId("gnd"));
            b.Connect(PinId.Of(r2.Id, "1"), new NetId("mid"));
            b.Connect(PinId.Of(r1.Id, "2"), new NetId("mid"));
            b.Connect(PinId.Of(r1.Id, "1"), new NetId("vin"));
            b.Connect(PinId.Of(v1.Id, "neg"), new NetId("gnd"));
            b.Connect(PinId.Of(v1.Id, "pos"), new NetId("vin"));

            SelfTestHost.CheckEqual(a.ToNetlistText(), b.ToNetlistText(),
                "graph: the netlist text is identical regardless of insertion order");

            // And it is not trivially equal (both empty) -- assert real content.
            string text = a.ToNetlistText();
            SelfTestHost.Check(text.Contains("r1.2") && text.Contains("r2.1"),
                "graph: the netlist text actually lists the middle node's pins");
            SelfTestHost.Check(text.Contains("* gnd"),
                "graph: the ground net is marked in the netlist text");
        }

        /// <summary>Ids travel through JSON keys, log lines and file names. A
        /// space or a quote in one makes at least one of those ambiguous, so
        /// the alphabet is closed at construction rather than escaped later.</summary>
        private static void IdsRejectAmbiguousText()
        {
            bool rejected = false;
            try { new ComponentInstanceId("r 3"); }
            catch (ArgumentException) { rejected = true; }
            SelfTestHost.Check(rejected, "graph: an id containing a space is refused");

            bool emptyRejected = false;
            try { new NetId(""); }
            catch (ArgumentException) { emptyRejected = true; }
            SelfTestHost.Check(emptyRejected, "graph: an empty net id is refused");

            // The allowed alphabet must actually work, including ground-style
            // names that the rest of the project already uses.
            bool accepted = true;
            try
            {
                new NetId("n$vdiv_mid");
                new ComponentInstanceId("r3");
                new PinId("u1.pin-7");
                new StateVariableId("c1.da2");
            }
            catch (ArgumentException) { accepted = false; }
            SelfTestHost.Check(accepted, "graph: ids accept the project's existing naming style");

            // PinId splits cleanly into owner and pin.
            var pin = new PinId("r3.1");
            SelfTestHost.CheckEqual(new ComponentInstanceId("r3"), pin.Owner,
                "graph: a pin id knows its owner");
            SelfTestHost.CheckEqual("1", pin.PinName, "graph: a pin id knows its pin name");

            // A state variable id splits into owner and variable, exactly like
            // a pin id. The loader needs Owner to report WHICH component a stale
            // snapshot belongs to; without it the build fails at
            // LabProject.cs:350, which is how this was found.
            var state = new StateVariableId("c1.da2");
            SelfTestHost.CheckEqual(new ComponentInstanceId("c1"), state.Owner,
                "graph: a state variable id knows its owner");
            SelfTestHost.CheckEqual("da2", state.Variable,
                "graph: a state variable id knows its variable name");

            // A malformed id must not throw on these accessors: the loader
            // calls Owner before it has decided the document is trustworthy.
            var malformed = new StateVariableId("nodot");
            SelfTestHost.Check(malformed.Owner.IsEmpty,
                "graph: a state id with no separator has an empty owner, not a crash");
            SelfTestHost.CheckEqual("", malformed.Variable,
                "graph: a state id with no separator has an empty variable name");

            // A state variable name may not contain the separator, or the id
            // could not be split back unambiguously.
            bool sepRejected = false;
            try { StateVariableId.Of(new ComponentInstanceId("c1"), "da.2"); }
            catch (ArgumentException) { sepRejected = true; }
            SelfTestHost.Check(sepRejected,
                "graph: a state variable name may not contain the id separator");
        }
    }
}
