// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabProjectTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 2: the project document.
//
// A round-trip test is worthless if it only checks "it loaded". These cases
// are written to fail on the four defects a naive implementation has:
//
//   1. save(load(x)) != save(x)            -- because the writer is not
//                                             deterministic or loses a field
//   2. a NEWER schema loads partially      -- silently dropping data
//   3. a foreign JSON parses into an      -- an empty project that looks fine
//      empty circuit
//   4. state reloads by POSITION           -- the wrong physics into every
//                                             variable after a model change
//
// Case 4 is the one worth writing carefully: the defect it guards is
// invisible until a model's state order changes, months later, and then it
// produces plausible but wrong numbers.
//
// Handbook: §5.3, §21, §24. Architecture: Law 1, D3.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class LabProjectTests
    {
        private static LabProject BuildDivider()
        {
            var project = new LabProject { Title = "Divider", AppVersion = "test" };
            CircuitGraph g = project.Graph;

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

            ComponentInstance c1 = g.AddComponent(new ComponentInstanceId("c1"),
                new ComponentDefinitionId("capacitor.ceramic.x7r"), "C1");
            g.SetPins(c1.Id, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });

            Net gnd = g.AddNet(new NetId("gnd"), true);
            Net vin = g.AddNet(new NetId("vin"), false);
            Net mid = g.AddNet(new NetId("mid"), false);
            mid.Name = "n$div_mid";

            g.Connect(PinId.Of(v1.Id, "pos"), vin.Id);
            g.Connect(PinId.Of(v1.Id, "neg"), gnd.Id);
            g.Connect(PinId.Of(r1.Id, "1"), vin.Id);
            g.Connect(PinId.Of(r1.Id, "2"), mid.Id);
            g.Connect(PinId.Of(r2.Id, "1"), mid.Id);
            g.Connect(PinId.Of(r2.Id, "2"), gnd.Id);
            g.Connect(PinId.Of(c1.Id, "1"), mid.Id);
            g.Connect(PinId.Of(c1.Id, "2"), gnd.Id);
            return project;
        }

        public static void Run()
        {
            TheRoundTripIsByteIdentical();
            TheNetlistSurvivesTheRoundTrip();
            ANewerSchemaIsRefusedNotPartiallyLoaded();
            AForeignDocumentIsRefusedRatherThanParsedEmpty();
            StateIsKeyedByIdSoOrderDoesNotMatter();
            NoStateAndEmptyStateAreDifferent();
            AMalformedFieldNamesItself();
            AStaleSnapshotIsReportedNotApplied();
            TheBoardLayoutSurvivesTheRoundTrip();
            AV1DocumentIsMigratedAndNothingIsInvented();
            ThePlacementAuditNamesThePartsItCannotDraw();
            CloneMatchesTheJsonRoundTrip();
            CloneIsIndependentOfTheOriginal();
        }

        // -----------------------------------------------------------------
        // VH-01: Clone replaced the FromJson(ToJson()) round-trip on the
        // editing hot paths (every physical edit through
        // ProjectPhysicalEdits.Copy, every bench capture through
        // SnapshotBenchDocument). It must
        // therefore hold the round-trip's own contract — byte-identical JSON
        // — and hand back a document that shares no mutable structure with
        // its original.
        // -----------------------------------------------------------------
        private static void CloneMatchesTheJsonRoundTrip()
        {
            LabProject original = BuildDivider();
            original.AppVersion = "test-build";
            original.AutomaticCableMode = WireRoutingMode.Pcb45;
            original.ProbeLoading = "Ideal";
            original.AmbientCelsius = 40.0;
            original.State = new StateSnapshot();
            original.State.Set(new StateVariableId("c1.da1"), 0.0031);
            original.State.ModelVersions["resistor.metal-film"] = 2;
            original.Placements.Set(new ComponentInstanceId("v1"),
                new Placement(-0.045, 0.004, 0.003, 0.0));
            original.Placements.Set(new ComponentInstanceId("r1"),
                new Placement(-0.015, 0.004, 0.0035, Math.PI / 2));
            original.Values.Set(new ComponentInstanceId("v1"), new PartValue(null,
                ParameterSpec.Exact("V", "V", 12.0,
                    new Provenance(SourceKind.UserDefined, "typed by the user"))));
            original.Values.Set(new ComponentInstanceId("r1"),
                new PartValue(ParameterSpec.Exact("R", "ohm", 4700.0,
                    new Provenance(SourceKind.Datasheet, "Vishay MRS25", "table 2", 1.0))));

            string viaOriginal = original.ToJson();
            ProjectLoadResult loaded = LabProject.FromJson(viaOriginal);
            SelfTestHost.Check(loaded.Ok, "VH-01: the fixture loads", loaded.Detail);
            if (!loaded.Ok) return;

            LabProject cloned = original.Clone();
            SelfTestHost.CheckEqual(viaOriginal, cloned.ToJson(),
                "VH-01: Clone serializes byte-identically to the document the " +
                "JSON round-trip would have produced");
            SelfTestHost.CheckEqual(loaded.Project.ToJson(), cloned.ToJson(),
                "VH-01: Clone == FromJson(ToJson()) — the editing hot paths may " +
                "trust Clone with the contract the round-trip used to enforce");
            SelfTestHost.Check(cloned.ContentRefusalDetail() == null,
                "VH-01: a document cloned from a valid document passes the " +
                "loader's content checks");

            // Every structural field must be a COPY, not an alias: a shared
            // reference here is exactly the defect class VH-01 removed from
            // the snapshot's graph.
            SelfTestHost.Check(!ReferenceEquals(original.Graph, cloned.Graph),
                "VH-01: the graph is cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.Placements, cloned.Placements),
                "VH-01: the placement map is copied, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.Values, cloned.Values),
                "VH-01: the value map is copied, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.State, cloned.State),
                "VH-01: the physics state is copied, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.Breadboards, cloned.Breadboards),
                "VH-01: the breadboard workspace is cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.BreadboardSeats, cloned.BreadboardSeats),
                "VH-01: the seat map is cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.WireRoutes, cloned.WireRoutes),
                "VH-01: the wire routes are cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.DcSupply, cloned.DcSupply),
                "VH-01: the DC supply is cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.Generator, cloned.Generator),
                "VH-01: the signal generator is cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.InstrumentLayout, cloned.InstrumentLayout),
                "VH-01: the instrument layout is cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.Scope, cloned.Scope),
                "VH-01: the scope is cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.PhysicalParts, cloned.PhysicalParts),
                "VH-01: the physical parts are cloned, not shared");
            SelfTestHost.Check(!ReferenceEquals(original.PhysicalSettings, cloned.PhysicalSettings),
                "VH-01: the physical settings are cloned, not shared");
        }

        private static void CloneIsIndependentOfTheOriginal()
        {
            LabProject original = BuildDivider();
            original.Title = "original";
            original.Placements.Set(new ComponentInstanceId("v1"),
                new Placement(1.0, 2.0, 3.0, 0.0));

            LabProject cloned = original.Clone();
            cloned.Title = "copy";
            cloned.Placements.Set(new ComponentInstanceId("v1"),
                new Placement(9.0, 9.0, 9.0, 0.0));
            cloned.Graph.AddComponent(new ComponentInstanceId("x1"),
                new ComponentDefinitionId("resistor.metal-film"), "X1");

            SelfTestHost.CheckEqual("original", original.Title,
                "VH-01: a title written on the clone never reaches the original");
            Placement kept;
            bool got = original.Placements.TryGet(new ComponentInstanceId("v1"), out kept);
            SelfTestHost.Check(got, "VH-01: the original keeps its placement");
            if (got)
                SelfTestHost.CheckEqual(1.0, kept.X,
                    "VH-01: a placement written on the clone never reaches the original");
            SelfTestHost.CheckEqual(4, original.Graph.ComponentCount,
                "VH-01: a component added to the clone's graph never reaches the original");
            SelfTestHost.CheckEqual(5, cloned.Graph.ComponentCount,
                "VH-01: the clone kept the component it was given");
            SelfTestHost.Check(original.ToJson() != cloned.ToJson(),
                "VH-01: after the divergence the two documents serialize differently");
        }

        // -----------------------------------------------------------------
        // R297 §4 item 8, the half that was silent: the NETLIST round-tripped
        // and the BOARD DID NOT. A save that keeps the circuit and loses the
        // layout is a save that lies about what it saved.
        // -----------------------------------------------------------------
        private static void TheBoardLayoutSurvivesTheRoundTrip()
        {
            LabProject original = BuildDivider();
            original.State = new StateSnapshot();

            // A layout with a rotation, a negative coordinate and a nonzero z:
            // anything that assumed "x,y only" or "everything is positive"
            // fails here rather than on the user's screen.
            original.Placements.Set(new ComponentInstanceId("v1"),
                new Placement(-0.045, 0.004, 0.003, 0.0));
            original.Placements.Set(new ComponentInstanceId("r1"),
                new Placement(-0.015, 0.004, 0.0035, Math.PI / 2));
            original.Placements.Set(new ComponentInstanceId("c1"),
                new Placement(0.018, -0.021, 0.0, -1.2345));

            string text = original.ToJson();
            ProjectLoadResult loaded = LabProject.FromJson(text);
            SelfTestHost.Check(loaded.Ok, "project: the board layout loads: " + loaded.Detail);
            if (!loaded.Ok) return;

            SelfTestHost.CheckEqual(3, loaded.Project.Placements.Count,
                "project: all three placements came back");

            Placement r1;
            bool got = loaded.Project.Placements.TryGet(new ComponentInstanceId("r1"), out r1);
            SelfTestHost.Check(got, "project: r1 has a placement after the round trip");
            if (got)
            {
                // EXACT, not approximate. The writer uses round-trip ("R")
                // formatting precisely so this can be an equality assertion;
                // if it ever has to become a tolerance, the format string is
                // the thing that broke, not the test.
                SelfTestHost.CheckEqual(-0.015, r1.X, "project: r1.x survives exactly");
                SelfTestHost.CheckEqual(0.004, r1.Y, "project: r1.y survives exactly");
                SelfTestHost.CheckEqual(0.0035, r1.Z,
                    "project: r1.z survives exactly, so z is not dropped");
                SelfTestHost.CheckEqual(Math.PI / 2, r1.RotationRadians,
                    "project: r1's rotation survives exactly");
            }

            // And the whole document is byte-stable, which is the strongest
            // form of this claim: save -> load -> save is the same file.
            string again = loaded.Project.ToJson();
            SelfTestHost.CheckEqual(text, again,
                "project: save -> load -> save with placements is byte-identical");

            // The two halves must agree, in one direction: the layout is in
            // the document, and the CIRCUIT is unaffected by it. If placement
            // had leaked into the graph, this netlist would change.
            SelfTestHost.CheckEqual(original.Graph.ToNetlistText(),
                loaded.Project.Graph.ToNetlistText(),
                "project: the netlist is unchanged by the layout, so placement "
                + "is in the document and not in the circuit");
        }

        // -----------------------------------------------------------------
        // The migration, exercised by its own fixture rather than only as a
        // side effect of the older tests.
        // -----------------------------------------------------------------
        private static void AV1DocumentIsMigratedAndNothingIsInvented()
        {
            string v1 =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"schemaVersion\": 1,\n"
                + "  \"appVersion\": \"1.0\",\n  \"title\": \"old board\",\n"
                + "  \"components\": [],\n  \"nets\": [],\n"
                + "  \"state\": null\n}\n";

            ProjectLoadResult loaded = LabProject.FromJson(v1);
            SelfTestHost.Check(loaded.Ok, "project: a v1 document still loads: " + loaded.Detail);
            if (!loaded.Ok) return;

            // The migration is a CHAIN: v1 -> v2 -> v3. Asserting "v2" here
            // pinned the test to one link and would fail the moment a new
            // version was added, which is what happened -- it then certified
            // the version BEFORE the one the file was just saved as. What the
            // contract actually says is "a v1 file opens at the CURRENT
            // version", so that is what is asserted.
            SelfTestHost.CheckEqual(LabProject.CurrentSchemaVersion, loaded.Project.SchemaVersion,
                "project: a v1 document migrates all the way to the current schema");
            SelfTestHost.CheckEqual(0, loaded.Project.Placements.Count,
                "project: the migration invents NO layouts — a v1 file never "
                + "contained one, and a guestimate would be a claim the file "
                + "did not make");
            SelfTestHost.CheckEqual("old board", loaded.Project.Title,
                "project: the migration does not disturb anything it did not "
                + "come to change");
        }

        private static void ThePlacementAuditNamesThePartsItCannotDraw()
        {
            LabProject project = BuildDivider();
            project.Placements.Set(new ComponentInstanceId("v1"),
                new Placement(0, 0, 0, 0));
            project.Placements.Set(new ComponentInstanceId("ghost9"),
                new Placement(0, 0, 0, 0));

            System.Collections.Generic.List<ComponentInstanceId> unplaced;
            System.Collections.Generic.List<ComponentInstanceId> ghosts;
            project.Placements.Audit(project.Graph, out unplaced, out ghosts);

            // BuildDivider has v1, r1, r2, c1: one is placed, three are not.
            SelfTestHost.CheckEqual(3, unplaced.Count,
                "audit: three parts have no position and must be reported, not "
                + "drawn at the origin where they would overlap");
            SelfTestHost.CheckEqual(1, ghosts.Count,
                "audit: a placement naming a component that is not in the "
                + "circuit is reported as a ghost, not silently kept");
        }

        /// <summary>save -> load -> save must produce the same bytes. Anything
        /// less means the writer loses something the reader accepted.</summary>
        private static void TheRoundTripIsByteIdentical()
        {
            LabProject original = BuildDivider();
            original.State = new StateSnapshot();
            original.State.Set(new StateVariableId("c1.da1"), 0.0031);
            original.State.Set(new StateVariableId("r1.Tj"), 41.25);
            original.State.ModelVersions["resistor.metal-film"] = 2;

            string first = original.ToJson();
            ProjectLoadResult loaded = LabProject.FromJson(first);
            SelfTestHost.Check(loaded.Ok, "project: a saved project loads",
                loaded.Detail);
            if (!loaded.Ok) return;

            string second = loaded.Project.ToJson();
            SelfTestHost.CheckEqual(first, second,
                "project: save -> load -> save is byte-identical");

            SelfTestHost.CheckEqual("Divider", loaded.Project.Title,
                "project: the title survives the round trip");
            SelfTestHost.CheckEqual(4, loaded.Project.Graph.ComponentCount,
                "project: all four components survive");
            SelfTestHost.CheckEqual(3, loaded.Project.Graph.NetCount,
                "project: all three nets survive");
            SelfTestHost.CheckEqual(8, loaded.Project.Graph.PinConnectionCount,
                "project: all eight pin connections survive");
            SelfTestHost.CheckEqual("n$div_mid",
                loaded.Project.Graph.Net(new NetId("mid")).Name,
                "project: the net's human name survives");
            SelfTestHost.Check(loaded.Project.Graph.Net(new NetId("gnd")).IsGround,
                "project: the ground flag survives");
            SelfTestHost.CheckEqual(PinElectricalType.PowerInput,
                loaded.Project.Graph.Component(new ComponentInstanceId("v1")).TypeOf("neg"),
                "project: a pin's electrical type survives, not just its name");

            // The state must survive exactly, including a value whose shortest
            // round-trip form is not the shortest decimal.
            double v;
            SelfTestHost.Check(loaded.Project.State != null
                && loaded.Project.State.TryGet(new StateVariableId("r1.Tj"), out v)
                && v == 41.25,
                "project: a state value survives exactly");
            int modelVersion;
            SelfTestHost.Check(loaded.Project.State.ModelVersions.TryGetValue(
                "resistor.metal-film", out modelVersion) && modelVersion == 2,
                "project: the model version that produced the state is stored");
        }

        /// <summary>The netlist text is what a test compares instead of geometry
        /// coordinates, so it must be identical across the trip.</summary>
        private static void TheNetlistSurvivesTheRoundTrip()
        {
            LabProject original = BuildDivider();
            string before = original.Graph.ToNetlistText();
            ProjectLoadResult loaded = LabProject.FromJson(original.ToJson());
            SelfTestHost.Check(loaded.Ok, "project: netlist case loaded");
            if (!loaded.Ok) return;
            SelfTestHost.CheckEqual(before, loaded.Project.Graph.ToNetlistText(),
                "project: the netlist text is identical after a round trip");
        }

        /// <summary>
        /// THE safety case. A v99 document must be refused with a message that
        /// tells the user what to do. If this ever loads, a user opening their
        /// project on an older install loses data silently.
        /// </summary>
        private static void ANewerSchemaIsRefusedNotPartiallyLoaded()
        {
            string future =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"schemaVersion\": 99,\n"
                + "  \"components\": [],\n  \"nets\": [],\n"
                + "  \"somethingFromTheFuture\": { \"quantum\": true }\n}\n";

            ProjectLoadResult result = LabProject.FromJson(future);
            SelfTestHost.CheckEqual(ProjectLoadOutcome.NewerThanCode, result.Outcome,
                "project: a newer schema is refused");
            SelfTestHost.Check(result.Project == null,
                "project: a refused document yields NO project at all");
            SelfTestHost.Check(result.Detail.Contains("99"),
                "project: the refusal names the file's schema version",
                "detail: " + result.Detail);
            SelfTestHost.Check(result.Detail.Contains("newer"),
                "project: the refusal explains which build to use",
                "detail: " + result.Detail);
        }

        /// <summary>A document from another product, or plain JSON that happens
        /// to be a list, must not become an empty working circuit.</summary>
        private static void AForeignDocumentIsRefusedRatherThanParsedEmpty()
        {
            ProjectLoadResult wrongKind = LabProject.FromJson(
                "{ \"kind\": \"some.other.tool\", \"schemaVersion\": 1 }");
            SelfTestHost.CheckEqual(ProjectLoadOutcome.ForeignProduct, wrongKind.Outcome,
                "project: another product's document is refused");
            SelfTestHost.Check(wrongKind.Detail.Contains("some.other.tool"),
                "project: the refusal names the kind it found");

            ProjectLoadResult noKind = LabProject.FromJson("{ \"schemaVersion\": 1 }");
            SelfTestHost.CheckEqual(ProjectLoadOutcome.ForeignProduct, noKind.Outcome,
                "project: JSON with no 'kind' is refused, not treated as empty");

            ProjectLoadResult notJson = LabProject.FromJson("R1 1 2 1000\nR2 2 0 1000\n");
            SelfTestHost.CheckEqual(ProjectLoadOutcome.NotAProject, notJson.Outcome,
                "project: a bare SPICE deck is refused with a parse message");

            ProjectLoadResult empty = LabProject.FromJson("");
            SelfTestHost.CheckEqual(ProjectLoadOutcome.NotAProject, empty.Outcome,
                "project: an empty file is refused");

            ProjectLoadResult array = LabProject.FromJson("[1,2,3]");
            SelfTestHost.CheckEqual(ProjectLoadOutcome.NotAProject, array.Outcome,
                "project: a JSON array root is refused");
        }

        /// <summary>
        /// The D3 case. Two snapshots with the same variables in a DIFFERENT
        /// order must load into the same map. If state were stored positionally,
        /// the second document would silently swap Tj and the DA branch — and
        /// the result would look like physics, not like a bug.
        /// </summary>
        private static void StateIsKeyedByIdSoOrderDoesNotMatter()
        {
            string orderA =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"schemaVersion\": 1,\n"
                + "  \"components\": [],\n  \"nets\": [],\n"
                + "  \"state\": { \"r1.Tj\": 41.25, \"c1.da1\": 0.0031 }\n}\n";
            string orderB =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"schemaVersion\": 1,\n"
                + "  \"components\": [],\n  \"nets\": [],\n"
                + "  \"state\": { \"c1.da1\": 0.0031, \"r1.Tj\": 41.25 }\n}\n";

            ProjectLoadResult a = LabProject.FromJson(orderA);
            ProjectLoadResult b = LabProject.FromJson(orderB);
            SelfTestHost.Check(a.Ok && b.Ok, "project: both state orders load");
            if (!a.Ok || !b.Ok) return;

            double ta, tb, da, db;
            bool gotA = a.Project.State.TryGet(new StateVariableId("r1.Tj"), out ta);
            bool gotB = b.Project.State.TryGet(new StateVariableId("r1.Tj"), out tb);
            SelfTestHost.Check(gotA && gotB && ta == tb && ta == 41.25,
                "project: r1.Tj is 41.25 in both documents regardless of order");
            gotA = a.Project.State.TryGet(new StateVariableId("c1.da1"), out da);
            gotB = b.Project.State.TryGet(new StateVariableId("c1.da1"), out db);
            SelfTestHost.Check(gotA && gotB && da == db && da == 0.0031,
                "project: c1.da1 is 0.0031 in both documents regardless of order");
        }

        /// <summary>"No memory carried over" and "memory with every value zero"
        /// are physically different: a warm restart must not treat an un-saved
        /// snapshot as a snapshot of a cold circuit.</summary>
        private static void NoStateAndEmptyStateAreDifferent()
        {
            LabProject noState = BuildDivider();
            noState.State = null;
            ProjectLoadResult loadedNoState = LabProject.FromJson(noState.ToJson());
            SelfTestHost.Check(loadedNoState.Ok, "project: a project with no state loads");
            SelfTestHost.Check(loadedNoState.Project.State == null,
                "project: a saved null state reloads as null, not as an empty map");

            LabProject emptyState = BuildDivider();
            emptyState.State = new StateSnapshot();
            ProjectLoadResult loadedEmpty = LabProject.FromJson(emptyState.ToJson());
            SelfTestHost.Check(loadedEmpty.Ok, "project: a project with an empty state loads");
            SelfTestHost.Check(loadedEmpty.Project.State != null,
                "project: an empty-but-present state stays present");
            SelfTestHost.CheckEqual(0, loadedEmpty.Project.State.Values.Count,
                "project: an empty state has zero values");
        }

        /// <summary>
        /// A snapshot can outlive the component it belongs to: the user saved a
        /// warm state, then deleted the capacitor. Loading that snapshot
        /// silently would restore physics for a part that is not there, and the
        /// next warm restart would have nowhere to put it.
        /// </summary>
        private static void AStaleSnapshotIsReportedNotApplied()
        {
            LabProject project = BuildDivider();
            project.State = new StateSnapshot();
            project.State.Set(new StateVariableId("c1.da1"), 0.0031);   // c1 exists
            project.State.Set(new StateVariableId("c9.da1"), 0.5);      // c9 does not

            ProjectLoadResult result = LabProject.FromJson(project.ToJson());
            SelfTestHost.Check(result.Ok,
                "project: a stale-state document still loads (the data is not lost)",
                result.Detail);
            if (!result.Ok) return;

            bool reportedStale = false;
            for (int i = 0; i < result.Problems.Count; i++)
            {
                GraphProblem problem = result.Problems[i];
                if (problem.Object == "c9.da1"
                    && string.Equals(problem.Severity, "warning", StringComparison.Ordinal))
                    reportedStale = true;
            }
            SelfTestHost.Check(reportedStale,
                "project: state for a deleted component is reported by name");

            bool reportedPresent = false;
            for (int i = 0; i < result.Problems.Count; i++)
                if (result.Problems[i].Object == "c1.da1") reportedPresent = true;
            SelfTestHost.Check(!reportedPresent,
                "project: state for a component that still exists is NOT reported");

            double c9;
            SelfTestHost.Check(result.Project.State.TryGet(new StateVariableId("c9.da1"), out c9)
                && c9 == 0.5,
                "project: the stale value is kept, not silently dropped");
        }

        /// <summary>A malformed field must produce a message naming the object,
        /// not a cast exception from deep inside the parser.</summary>
        private static void AMalformedFieldNamesItself()
        {
            string badPin =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"schemaVersion\": 1,\n"
                + "  \"components\": [ { \"id\": \"r1\", \"definition\": \"resistor.metal-film\",\n"
                + "      \"pins\": [ { \"name\": \"1\", \"type\": \"Passive\", \"number\": 1 } ] } ],\n"
                + "  \"nets\": [ { \"id\": \"n1\", \"pins\": [ \"r1.9\" ] } ]\n}\n";
            ProjectLoadResult result = LabProject.FromJson(badPin);
            SelfTestHost.Check(!result.Ok,
                "project: a net naming a pin the component lacks does not load");
            SelfTestHost.Check(result.Detail.Contains("r1"),
                "project: the failure names the component at fault",
                "detail: " + result.Detail);

            string badState =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"schemaVersion\": 1,\n"
                + "  \"components\": [],\n  \"nets\": [],\n"
                + "  \"state\": { \"r1.Tj\": \"hot\" }\n}\n";
            ProjectLoadResult stateResult = LabProject.FromJson(badState);
            SelfTestHost.Check(!stateResult.Ok,
                "project: a non-numeric state value is refused");
            SelfTestHost.Check(stateResult.Detail.Contains("r1.Tj"),
                "project: the state failure names the variable",
                "detail: " + stateResult.Detail);

            string noVersion =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"components\": [],\n  \"nets\": []\n}\n";
            ProjectLoadResult versionResult = LabProject.FromJson(noVersion);
            SelfTestHost.CheckEqual(ProjectLoadOutcome.InvalidContent, versionResult.Outcome,
                "project: a document with no schemaVersion is refused");
        }
    }
}
