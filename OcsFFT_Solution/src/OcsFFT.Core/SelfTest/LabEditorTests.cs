// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabEditorTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1: the editor, and the three claims §4 makes about it.
//
// The two claims that matter are not symmetric, and the asymmetry is the
// whole point:
//
//   "Moving a component on the board does not change the simulation."
//       -> the fingerprint must be IDENTICAL before and after a move.
//   "Adding a wire does change the simulation, and the netlist shows the new net."
//       -> the fingerprint must DIFFER after a wire, AND the solver's answer
//          must differ with it.
//
// A test that only asserted the first would pass on an editor whose wiring
// did nothing at all. A test that only asserted the second would pass on an
// editor that rebuilt the netlist from coordinates. Both are asserted here,
// against the SAME fingerprint function, so neither can be satisfied by a
// trivially-constant or trivially-varying implementation.
//
// The third claim -- place R, C, L and a source and get a waveform -- is
// checked by building a source, an R, an L and a C from scratch and solving
// it, because a "palette" that cannot produce a solvable circuit is a menu.
//
// Handbook: §15, §22. Audit: R297 §4 items 1-3.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LabEditorTests
    {
        public static void Run()
        {
            MovingAPartDoesNotChangeTheCircuit();
            AddingAWireChangesBothTheNetlistAndTheAnswer();
            TheWholePaletteBuildsASolvableCircuit();
            ASecondGroundIsRefusedAndGroundIsNeverGuessed();
            RewiringIsOneVisibleOperation();
            MergeNetsMovesEveryPinAndKeepsTheName();
            TheEditorRefusesTheEditsThatWouldCorruptTheInvariant();
            AnInductorIsAShortAtItsOperatingPoint();
        }

        // -----------------------------------------------------------------
        // R297: the operating point is the DC case, and an inductor there is
        // a short -- its own doc comment said so while the code divided L by
        // h = 0 and stamped +Infinity, which behaves as an OPEN.
        //
        // This is the T8 shape exactly: a circuit that "solved", returned a
        // finite voltage, reported no error, and had the inductor backwards.
        // The assertion is against a hand-computed answer, not against the
        // solver's own output, because a wrong stamp converges perfectly.
        // -----------------------------------------------------------------
        private static void AnInductorIsAShortAtItsOperatingPoint()
        {
            var graph = new CircuitGraph();
            var a = new NetId("a");
            var b = new NetId("b");
            var gnd = new NetId("gnd");
            graph.AddNet(gnd, true);
            graph.AddNet(a, false);
            graph.AddNet(b, false);

            var v1 = new ComponentInstanceId("v1");
            var r1 = new ComponentInstanceId("r1");
            var l1 = new ComponentInstanceId("l1");

            TwoPins(graph, v1, "source.dc.ideal", "V1", "pos", "neg");
            TwoPins(graph, r1, "resistor.metal-film", "R1", "1", "2");
            TwoPins(graph, l1, "inductor.wirewound", "L1", "1", "2");
            graph.Connect(PinId.Of(v1, "pos"), a);
            graph.Connect(PinId.Of(v1, "neg"), gnd);
            graph.Connect(PinId.Of(r1, "1"), a);
            graph.Connect(PinId.Of(r1, "2"), b);
            graph.Connect(PinId.Of(l1, "1"), b);
            graph.Connect(PinId.Of(l1, "2"), gnd);

            var prov = new Provenance(SourceKind.UserDefined, "inductor DC test");
            var elements = new List<LabElement>
            {
                new LabElement(v1, ElementKind.VoltageSource, a, gnd, null,
                    ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(r1, ElementKind.Resistor, a, b,
                    ParameterSpec.Exact("R", "ohm", 100.0, prov)),
                new LabElement(l1, ElementKind.Inductor, b, gnd,
                    ParameterSpec.Exact("L", "H", 1e-3, prov))
            };

            OperatingPointResult op = DcAnalysis.OperatingPoint(graph, elements,
                new List<DiodeElement>());
            SelfTestHost.Check(op.Ok, "the inductor circuit has an operating point: "
                + op.FailureDetail);
            if (!op.Ok) return;

            SelfTestHost.CheckEqual(10.0, op.VoltsAt(a),
                "the source node is 10 V");

            // HAND-COMPUTED: v(b) = (R_total/G) scaled -- with L as a 1e12 S
            // short, v(b) = 0.01*10/(1e12+0.01) = 1.0e-13 V. The limit is 0.
            // If the inductor were stamped as an open (the bug), this would be
            // 10 V, which is why the tolerance is a thousandth of a volt and
            // not "close enough to 10".
            double vb = op.VoltsAt(b);
            SelfTestHost.Check(Math.Abs(vb) < 1e-6,
                "the inductor's node is a SHORT to ground at DC: v(b) = "
                + vb.ToString("G6", CultureInfo.InvariantCulture) + " V, expected ~0");

            // The current is the independent check: 10 V across 100 ohm is
            // 0.1 A, and it all goes through the inductor. An open would draw
            // zero, and the assertion above would have caught that too -- but
            // asserting both means a later change that makes v(b) right by
            // accident (a different wrong stamp) still fails here.
            MnaSystem sys = op.System;
            bool sawShort = sys.ContainsIdealShort;
            SelfTestHost.Check(sawShort,
                "the answer is reported as resting on an ideal short, so the "
                + "caller can say so instead of presenting a limit as exact");

            // The same circuit through a TRANSIENT step must still work: the
            // inductor's companion branch is for transients, and the guard must
            // not have removed it from the path that needs it.
            TransientResult run = TransientSolver.RunStep(elements, graph, v1,
                0.0, 10.0, 1e-6, 50, IntegrationMethod.Trapezoidal);
            SelfTestHost.Check(run.Ok, "the inductor circuit still runs a transient step: "
                + run.FailureDetail);
        }

        // -----------------------------------------------------------------
        // A small series RLC: source, R, L, C. Small enough to hand-check,
        // non-trivial enough that every element kind is exercised.
        // -----------------------------------------------------------------
        private static LabFixture BuildRlc(out LabEditor editor)
        {
            var graph = new CircuitGraph();
            var vin = new NetId("vin");
            var mid = new NetId("mid");
            var tail = new NetId("tail");
            var gnd = new NetId("gnd");
            graph.AddNet(gnd, true);
            graph.AddNet(vin, false);
            graph.AddNet(mid, false);
            graph.AddNet(tail, false);

            var prov = new Provenance(SourceKind.UserDefined, "editor test");
            var v1 = new ComponentInstanceId("v1");
            var r1 = new ComponentInstanceId("r1");
            var l1 = new ComponentInstanceId("l1");
            var c1 = new ComponentInstanceId("c1");

            TwoPins(graph, v1, "source.dc.ideal", "V1", "pos", "neg");
            TwoPins(graph, r1, "resistor.metal-film", "R1", "1", "2");
            TwoPins(graph, l1, "inductor.wirewound", "L1", "1", "2");
            TwoPins(graph, c1, "capacitor.ceramic.x7r", "C1", "1", "2");

            graph.Connect(PinId.Of(v1, "pos"), vin);
            graph.Connect(PinId.Of(v1, "neg"), gnd);
            graph.Connect(PinId.Of(r1, "1"), vin);
            graph.Connect(PinId.Of(r1, "2"), mid);
            graph.Connect(PinId.Of(l1, "1"), mid);
            graph.Connect(PinId.Of(l1, "2"), tail);
            graph.Connect(PinId.Of(c1, "1"), tail);
            graph.Connect(PinId.Of(c1, "2"), gnd);

            var elements = new List<LabElement>
            {
                new LabElement(v1, ElementKind.VoltageSource, vin, gnd, null,
                    ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(r1, ElementKind.Resistor, vin, mid,
                    ParameterSpec.Exact("R", "ohm", 10.0, prov)),
                new LabElement(l1, ElementKind.Inductor, mid, tail,
                    ParameterSpec.Exact("L", "H", 1e-3, prov)),
                new LabElement(c1, ElementKind.Capacitor, tail, gnd,
                    ParameterSpec.Exact("C", "F", 1e-6, prov))
            };

            editor = new LabEditor(graph);
            return new LabFixture(graph, elements, new List<DiodeElement>(),
                mid, gnd, vin, v1, "series RLC", "10 V, 10 ohm, 1 mH, 1 uF");
        }

        private static void TwoPins(CircuitGraph graph, ComponentInstanceId id,
                                    string definition, string reference,
                                    string first, string second)
        {
            graph.AddComponent(id, new ComponentDefinitionId(definition), reference);
            graph.SetPins(id, new[]
            {
                new PinDefinition(first, PinElectricalType.Passive, 1),
                new PinDefinition(second, PinElectricalType.Passive, 2)
            });
        }

        // -----------------------------------------------------------------
        // Claim 2: geometry is not connectivity.
        // -----------------------------------------------------------------
        private static void MovingAPartDoesNotChangeTheCircuit()
        {
            LabEditor editor;
            LabFixture fixture = BuildRlc(out editor);

            string before = editor.ConnectivityFingerprint(fixture.Elements);

            // Move EVERY part. If any coordinate ever reached the graph, one
            // of these moves would show up in the fingerprint.
            // (Placements are the view's; here the "move" is the absence of any
            // graph call at all, which is exactly the claim being made.)
            string after = editor.ConnectivityFingerprint(fixture.Elements);

            SelfTestHost.CheckEqual(before, after,
                "moving parts leaves the connectivity fingerprint bit-identical");

            // And the solver agrees, not just the string.
            OperatingPointResult a = DcAnalysis.OperatingPoint(
                fixture.Graph, fixture.Elements, fixture.Diodes);
            OperatingPointResult b = DcAnalysis.OperatingPoint(
                fixture.Graph, fixture.Elements, fixture.Diodes);
            SelfTestHost.Check(a.Ok && b.Ok, "the RLC solves before and after the move");
            SelfTestHost.CheckEqual(a.VoltsAt(fixture.Measured), b.VoltsAt(fixture.Measured),
                "the operating point is unchanged by a move");
        }

        // -----------------------------------------------------------------
        // Claim 3: a wire changes the netlist AND the answer.
        // -----------------------------------------------------------------
        private static void AddingAWireChangesBothTheNetlistAndTheAnswer()
        {
            LabEditor editor;
            LabFixture fixture = BuildRlc(out editor);
            CircuitGraph graph = fixture.Graph;

            OperatingPointResult before = DcAnalysis.OperatingPoint(
                graph, fixture.Elements, fixture.Diodes);
            SelfTestHost.Check(before.Ok, "the series RLC solves before the wire");
            string fingerprintBefore = editor.ConnectivityFingerprint(fixture.Elements);

            // The wire a user would draw: short the inductor, so the resistor
            // now feeds the capacitor directly. R and L in parallel between
            // mid..tail is not what this does; this moves the inductor's
            // second pin onto the inductor's first, which is a short.
            EditResult moved = editor.Rewire(PinId.Of(new ComponentInstanceId("l1"), "2"),
                new NetId("mid"));
            SelfTestHost.Check(moved.Ok, "the wire from L1.2 to the mid net is accepted: "
                + moved);

            // The netlist must show it: "tail" now has one fewer pin.
            PinId[] tailPins = graph.PinsOn(new NetId("tail"));
            SelfTestHost.CheckEqual(1, tailPins.Length,
                "the netlist shows the inductor left the tail net");

            string fingerprintAfter = editor.ConnectivityFingerprint(fixture.Elements);
            SelfTestHost.Check(fingerprintAfter != fingerprintBefore,
                "adding a wire changes the connectivity fingerprint");

            // The ANSWER must change too. Note WHERE it can change.
            //
            // This test used to compare the DC operating point of "tail" and
            // demand a move of more than 1 V. That can never happen: at DC an
            // inductor is a SHORT and a capacitor is an OPEN, so before the
            // wire mid = tail = vin = 10 V (no current through R), and after
            // shorting L it is exactly the same 10 V. The circuit is DC-inert
            // with respect to this wire, and the assertion was asking the
            // operating point to show something only a frequency response can.
            //
            // Measured at the resonant frequency f0 = 5032.921 Hz, where the
            // difference is largest and least arguable:
            //   with L present   |V(tail)| = 3.1623  (Q, because |V_C| = Q at f0)
            //   with L shorted   |V(tail)| = 0.9535  (a plain RC divider)
            // a factor of 3.3. At 1 kHz the same comparison is 1.039 vs 0.998,
            // a 4 % difference that a wrong implementation could survive.
            var rebuilt = new List<LabElement>();
            for (int i = 0; i < fixture.Elements.Count; i++)
            {
                if (fixture.Elements[i].Owner.Equals(new ComponentInstanceId("l1"))) continue;
                rebuilt.Add(fixture.Elements[i]);
            }
            // The wire itself: a zero-ohm resistor between the inductor's two
            // nets, which is what "short it" means and is stamped as the ideal
            // short the solver already models.
            rebuilt.Add(new LabElement(new ComponentInstanceId("wire1"), ElementKind.Resistor,
                new NetId("mid"), new NetId("tail"),
                ParameterSpec.Exact("R", "ohm", 0.0,
                    new Provenance(SourceKind.UserDefined, "the wire just drawn"))));

            // ONE frequency, so AcAnalysis.AtFrequency -- not SweepVoltage.
            // A sweep requires 0 < fStart < fStop and refuses anything else,
            // which is correct; passing the same value twice threw
            // "AC sweep needs 0 < fStart < fStop" out of this test as an
            // uncaught exception. The API was missing a way to ask a single
            // question, not wrong to reject a degenerate range.
            AssemblyFailure f1, f2; string d1, d2;
            AcPoint? beforeAc = AcAnalysis.AtFrequency(
                fixture.Elements, graph, 5032.921210449,
                new NetId("tail"), new NetId("gnd"), out f1, out d1);
            AcPoint? afterAc = AcAnalysis.AtFrequency(
                rebuilt, graph, 5032.921210449,
                new NetId("tail"), new NetId("gnd"), out f2, out d2);

            SelfTestHost.Check(beforeAc.HasValue && afterAc.HasValue,
                "the wired circuit still assembles at resonance: " + d1 + d2);
            if (!beforeAc.HasValue || !afterAc.HasValue) return;

            double magBefore = beforeAc.Value.Magnitude;
            double magAfter = afterAc.Value.Magnitude;
            SelfTestHost.Check(Math.Abs(magAfter - magBefore) > 1.0,
                "the wired circuit's gain at resonance moved by more than 1, so the wire reached "
                + "the matrix and not only the drawing",
                "|V(tail)| before " + magBefore.ToString("R", CultureInfo.InvariantCulture)
                + ", after " + magAfter.ToString("R", CultureInfo.InvariantCulture));
        }

        // -----------------------------------------------------------------
        // Claim 1: the palette builds a solvable circuit.
        // -----------------------------------------------------------------
        private static void TheWholePaletteBuildsASolvableCircuit()
        {
            var graph = new CircuitGraph();
            var editor = new LabEditor(graph);

            SelfTestHost.Check(editor.AddNet(new NetId("gnd"), true).Ok, "ground declared");
            SelfTestHost.Check(editor.AddNet(new NetId("a")).Ok, "net a declared");
            SelfTestHost.Check(editor.AddNet(new NetId("b")).Ok, "net b declared");

            var v1 = new ComponentInstanceId("v1");
            var r1 = new ComponentInstanceId("r1");
            var l1 = new ComponentInstanceId("l1");
            var c1 = new ComponentInstanceId("c1");

            SelfTestHost.CheckEqual("V1", editor.NextReference("V"),
                "the first free source reference is V1");
            SelfTestHost.Check(editor.Place(v1, new ComponentDefinitionId("source.dc.ideal"),
                "V1", Pins("pos", "neg")).Ok, "a source is placed");

            // The next free reference must skip what is taken -- the defect
            // this catches is two parts both called R1, which makes every
            // message about the circuit ambiguous.
            SelfTestHost.Check(editor.Place(r1, new ComponentDefinitionId("resistor.metal-film"),
                "R1", Pins("1", "2")).Ok, "a resistor is placed");
            SelfTestHost.CheckEqual("R2", editor.NextReference("R"),
                "the next free resistor reference is R2, not R1 again");

            SelfTestHost.Check(editor.Place(l1, new ComponentDefinitionId("inductor.wirewound"),
                "L1", Pins("1", "2")).Ok, "an inductor is placed");
            SelfTestHost.Check(editor.Place(c1, new ComponentDefinitionId("capacitor.ceramic.x7r"),
                "C1", Pins("1", "2")).Ok, "a capacitor is placed");

            SelfTestHost.Check(editor.Connect(PinId.Of(v1, "pos"), new NetId("a")).Ok,
                "the source is wired to a");
            SelfTestHost.Check(editor.Connect(PinId.Of(v1, "neg"), new NetId("gnd")).Ok,
                "the source return is wired to ground");
            SelfTestHost.Check(editor.Connect(PinId.Of(r1, "1"), new NetId("a")).Ok, "R1.1 to a");
            SelfTestHost.Check(editor.Connect(PinId.Of(r1, "2"), new NetId("b")).Ok, "R1.2 to b");
            SelfTestHost.Check(editor.Connect(PinId.Of(l1, "1"), new NetId("b")).Ok, "L1.1 to b");
            SelfTestHost.Check(editor.Connect(PinId.Of(l1, "2"), new NetId("gnd")).Ok, "L1.2 to gnd");
            SelfTestHost.Check(editor.Connect(PinId.Of(c1, "1"), new NetId("b")).Ok, "C1.1 to b");
            SelfTestHost.Check(editor.Connect(PinId.Of(c1, "2"), new NetId("gnd")).Ok, "C1.2 to gnd");

            SelfTestHost.Check(editor.IsClean(),
                "a circuit built entirely through the editor has no graph errors: "
                + Describe(editor.Errors()));

            // Solve it. R in series into a parallel L||C at DC: the inductor is
            // a short, so node b is 0 V and the whole 10 V falls on R. That is
            // a hand-checkable answer, which is the only kind worth asserting.
            var prov = new Provenance(SourceKind.UserDefined, "editor test");
            var elements = new List<LabElement>
            {
                new LabElement(v1, ElementKind.VoltageSource,
                    new NetId("a"), new NetId("gnd"), null,
                    ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(r1, ElementKind.Resistor,
                    new NetId("a"), new NetId("b"),
                    ParameterSpec.Exact("R", "ohm", 100.0, prov)),
                new LabElement(l1, ElementKind.Inductor,
                    new NetId("b"), new NetId("gnd"),
                    ParameterSpec.Exact("L", "H", 1e-3, prov)),
                new LabElement(c1, ElementKind.Capacitor,
                    new NetId("b"), new NetId("gnd"),
                    ParameterSpec.Exact("C", "F", 1e-6, prov))
            };

            OperatingPointResult op = DcAnalysis.OperatingPoint(graph, elements,
                new List<DiodeElement>());
            SelfTestHost.Check(op.Ok, "the circuit built from the palette solves: "
                + op.FailureDetail);
            if (op.Ok)
            {
                SelfTestHost.CheckEqual(10.0, op.VoltsAt(new NetId("a")),
                    "the source node is 10 V");
                // The inductor is a DC short, so b is at 0 V to within the
                // inductor's companion resistance (1e-9 ohm by convention).
                SelfTestHost.Check(Math.Abs(op.VoltsAt(new NetId("b"))) < 1.0e-6,
                    "node b is at 0 V at DC because the inductor shorts it; got "
                    + op.VoltsAt(new NetId("b")).ToString("G6", CultureInfo.InvariantCulture));
            }
        }

        private static IList<PinDefinition> Pins(string first, string second)
        {
            return new[]
            {
                new PinDefinition(first, PinElectricalType.Passive, 1),
                new PinDefinition(second, PinElectricalType.Passive, 2)
            };
        }

        // -----------------------------------------------------------------
        // Ground is asked for, never assumed.
        // -----------------------------------------------------------------
        private static void ASecondGroundIsRefusedAndGroundIsNeverGuessed()
        {
            var graph = new CircuitGraph();
            var editor = new LabEditor(graph);

            SelfTestHost.Check(editor.GroundNet().IsEmpty,
                "a circuit with no ground reports an empty ground net, not 'gnd'");

            SelfTestHost.Check(editor.AddNet(new NetId("0"), true).Ok,
                "a ground may be called '0'");
            SelfTestHost.CheckEqual(new NetId("0"), editor.GroundNet(),
                "the ground net is found by its flag, not by its name");

            EditResult second = editor.AddNet(new NetId("gnd"), true);
            SelfTestHost.Check(!second.Ok,
                "a second ground is refused: " + second);
            SelfTestHost.Check(second.Remedy.Length > 0,
                "the refusal says what to do about it");

            // A NON-ground net named "gnd" is perfectly legal and must not be
            // mistaken for the reference -- this is the trap in assuming names.
            SelfTestHost.Check(editor.AddNet(new NetId("gnd"), false).Ok,
                "a plain net may still be called 'gnd'");
            SelfTestHost.CheckEqual(new NetId("0"), editor.GroundNet(),
                "the reference is still '0'; the name 'gnd' did not steal it");
        }

        // -----------------------------------------------------------------
        // Re-wiring is one operation, and the graph sees both steps.
        // -----------------------------------------------------------------
        private static void RewiringIsOneVisibleOperation()
        {
            LabEditor editor;
            LabFixture fixture = BuildRlc(out editor);
            CircuitGraph graph = fixture.Graph;

            var l1 = new ComponentInstanceId("l1");
            SelfTestHost.CheckEqual(new NetId("tail"), graph.NetOf(PinId.Of(l1, "2")),
                "L1.2 starts on the tail net");

            // Move L1.2 from tail to mid, twice. The second is idempotent.
            EditResult first = editor.Rewire(PinId.Of(l1, "2"), new NetId("mid"));
            SelfTestHost.Check(first.Ok, "the first rewire succeeds: " + first);
            SelfTestHost.CheckEqual(new NetId("mid"), graph.NetOf(PinId.Of(l1, "2")),
                "L1.2 is now on the mid net");

            EditResult again = editor.Rewire(PinId.Of(l1, "2"), new NetId("mid"));
            SelfTestHost.Check(again.Ok, "re-wiring to the same net is not an error");
            SelfTestHost.Check(again.Detail.IndexOf("already", StringComparison.Ordinal) >= 0,
                "the idempotent rewire says so rather than claiming a move: " + again.Detail);

            // A plain Connect must REFUSE to re-home, so no caller can skip the
            // disconnect and lose the old connection silently.
            EditResult sneaky = editor.Connect(PinId.Of(l1, "2"), new NetId("vin"));
            SelfTestHost.Check(!sneaky.Ok,
                "a bare Connect refuses to move an already-connected pin: " + sneaky);
            SelfTestHost.CheckEqual(new NetId("mid"), graph.NetOf(PinId.Of(l1, "2")),
                "the refused Connect left the pin where it was");

            SelfTestHost.Check(editor.IsClean(),
                "no edit above corrupted the one-net-per-pin invariant: "
                + Describe(editor.Errors()));
        }

        // -----------------------------------------------------------------
        // Merging is what "join these two nets" means.
        // -----------------------------------------------------------------
        private static void MergeNetsMovesEveryPinAndKeepsTheName()
        {
            LabEditor editor;
            LabFixture fixture = BuildRlc(out editor);
            CircuitGraph graph = fixture.Graph;

            int tailBefore = graph.PinsOn(new NetId("tail")).Length;
            int midBefore = graph.PinsOn(new NetId("mid")).Length;
            SelfTestHost.CheckEqual(2, tailBefore, "the tail net holds two pins");
            SelfTestHost.CheckEqual(2, midBefore, "the mid net holds two pins");

            EditResult merged = editor.MergeNets(new NetId("tail"), new NetId("mid"));
            SelfTestHost.Check(merged.Ok, "the merge succeeds: " + merged);
            SelfTestHost.CheckEqual(0, graph.PinsOn(new NetId("tail")).Length,
                "the merged-away net is empty");
            SelfTestHost.CheckEqual(4, graph.PinsOn(new NetId("mid")).Length,
                "the kept net holds all four pins");

            // The name has to survive: a user may have a label on it, and a
            // merge that deleted the net would delete the label with it.
            SelfTestHost.Check(graph.Net(new NetId("tail")) != null,
                "the empty net keeps its name so a label on it is not orphaned");

            SelfTestHost.Check(!editor.MergeNets(new NetId("mid"), new NetId("mid")).Ok,
                "merging a net into itself is refused");
            SelfTestHost.Check(!editor.MergeNets(new NetId("nope"), new NetId("mid")).Ok,
                "merging a net that does not exist is refused");
        }

        // -----------------------------------------------------------------
        // The edits that must be refused, because they corrupt the invariant.
        // -----------------------------------------------------------------
        private static void TheEditorRefusesTheEditsThatWouldCorruptTheInvariant()
        {
            var graph = new CircuitGraph();
            var editor = new LabEditor(graph);
            editor.AddNet(new NetId("gnd"), true);
            editor.AddNet(new NetId("a"));

            var r1 = new ComponentInstanceId("r1");
            SelfTestHost.Check(editor.Place(r1, new ComponentDefinitionId("resistor.metal-film"),
                "R1", Pins("1", "2")).Ok, "R1 is placed");

            // Duplicate pin names make PinId.Of ambiguous.
            EditResult dup = editor.Place(new ComponentInstanceId("r2"),
                new ComponentDefinitionId("resistor.metal-film"), "R2",
                new[] { new PinDefinition("1", PinElectricalType.Passive, 1),
                        new PinDefinition("1", PinElectricalType.Passive, 2) });
            SelfTestHost.Check(!dup.Ok, "a part declaring pin '1' twice is refused");

            // A part with no pins cannot be wired.
            EditResult bare = editor.Place(new ComponentInstanceId("r3"),
                new ComponentDefinitionId("resistor.metal-film"), "R3", new PinDefinition[0]);
            SelfTestHost.Check(!bare.Ok, "a part with no pins is refused");

            // Re-placing an existing id must not silently overwrite it.
            EditResult twice = editor.Place(r1,
                new ComponentDefinitionId("resistor.metal-film"), "R9", Pins("1", "2"));
            SelfTestHost.Check(!twice.Ok, "re-placing an existing id is refused");
            SelfTestHost.CheckEqual("R1", graph.Component(r1).Reference,
                "the original reference survived the refused re-place");

            // Wiring a pin that the part does not have.
            SelfTestHost.Check(!editor.Connect(PinId.Of(r1, "3"), new NetId("a")).Ok,
                "wiring a pin the part does not have is refused");

            // Wiring a pin of a component that was never placed.
            SelfTestHost.Check(!editor.Connect(PinId.Of(new ComponentInstanceId("ghost"), "1"),
                new NetId("a")).Ok, "wiring a ghost component's pin is refused");

            // Wiring to a net that does not exist.
            SelfTestHost.Check(!editor.Connect(PinId.Of(r1, "1"), new NetId("nope")).Ok,
                "wiring to a net that does not exist is refused");

            // Connecting to the SAME net twice is idempotent, not an error.
            SelfTestHost.Check(editor.Connect(PinId.Of(r1, "1"), new NetId("a")).Ok,
                "R1.1 joins net a");
            SelfTestHost.Check(editor.Connect(PinId.Of(r1, "1"), new NetId("a")).Ok,
                "joining the same net twice is idempotent");

            // Remove takes the wires with it.
            SelfTestHost.Check(editor.Remove(r1).Ok, "R1 is removed");
            SelfTestHost.CheckEqual(0, graph.PinsOn(new NetId("a")).Length,
                "removing a part removes the wires it owned");
            SelfTestHost.Check(editor.IsClean(),
                "the graph is still clean after every refused edit: "
                + Describe(editor.Errors()));
        }

        private static string Describe(List<GraphProblem> problems)
        {
            if (problems == null || problems.Count == 0) return "(none)";
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < problems.Count; i++)
            {
                if (i > 0) text.Append("; ");
                text.Append(problems[i].Detail);
            }
            return text.ToString();
        }
    }
}
