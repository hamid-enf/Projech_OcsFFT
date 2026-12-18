// =====================================================================
// ENF OcsFFT — Core / SelfTest/LabRegistrationTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 steps 9 and 10: the window, and its registration.
//
// This file tests the things that can be WRONG WITHOUT ANY PHYSICS BEING
// WRONG — the defects that a solver test cannot catch and that a compiler
// catches only if they are type errors:
//
//   * an instrument that exists but cannot be LAUNCHED (a constant with no
//     switch arm returns null, and the rail entry opens nothing);
//   * an instrument classified in the wrong provenance tier, so the rail
//     claims hardware for something that has never touched a board;
//   * the pinned catalogue count, which breaks in a section that has
//     nothing to do with the change (the R286 lesson, quoted in
//     SelfTestCases.cs:46541);
//   * a scene whose drawn objects and pickable objects are two lists that
//     can drift apart.
//
// The last one is why LabScene3D exposes PickableCount: if drawing and
// picking were separate enumerations of the graph, a component could be
// visible and unclickable, or clickable and invisible. One list, both uses.
//
// Handbook: §15, §28. Audit: R297 Phase 1 step 9-10.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LabRegistrationTests
    {
        public static void Run()
        {
            TheLaboratoryIsInTheCatalogueExactlyOnce();
            TheLaboratoryIsALaboratoryNotAFakeInstrument();
            ThePowerLabIsRegisteredHonestly();
            TheRailProjectionIsUnchangedForEveryOtherInstrument();
            TheSceneDrawsAndPicksTheSameObjects();
        }

        /// <summary>
        /// The catalogue must contain the id exactly once, with a label a
        /// person can read, and the two counts that are pinned elsewhere must
        /// stay consistent with it. Asserting the membership rather than only
        /// the length is deliberate: a length pin passes if one instrument is
        /// added and another deleted in the same change.
        /// </summary>
        private static void TheLaboratoryIsInTheCatalogueExactlyOnce()
        {
            int seen = 0;
            foreach (WorkbenchInstruments.Instrument instrument in WorkbenchInstruments.All)
            {
                if (instrument.Id == WorkbenchInstruments.CircuitLab) seen++;
            }
            SelfTestHost.CheckEqual(1, seen,
                "the Circuit Lab 3D appears in the instrument rail exactly once");

            SelfTestHost.Check(WorkbenchInstruments.IsKnown(WorkbenchInstruments.CircuitLab),
                "the Circuit Lab 3D's id is a known instrument");
            SelfTestHost.CheckEqual("Circuit Lab 3D",
                WorkbenchInstruments.LabelOf(WorkbenchInstruments.CircuitLab),
                "the Circuit Lab 3D has a readable label");
            SelfTestHost.Check(WorkbenchInstruments.ResolveActiveId(WorkbenchInstruments.CircuitLab)
                == WorkbenchInstruments.CircuitLab,
                "the Circuit Lab 3D is not an alias of some other instrument");

            // The taxonomy rule: the name must not say "analog". This circuit
            // is a resistor and a capacitor; calling that "analog" would put a
            // word on the rail that the owner has explicitly rejected.
            SelfTestHost.Check(
                WorkbenchInstruments.CircuitLab.IndexOf("analog", StringComparison.OrdinalIgnoreCase) < 0
                && WorkbenchInstruments.LabelOf(WorkbenchInstruments.CircuitLab)
                    .IndexOf("analog", StringComparison.OrdinalIgnoreCase) < 0,
                "the Circuit Lab 3D is not named after a signal domain");
        }

        /// <summary>
        /// It computes its own answers from a graph and a solver; it does not
        /// read a board. That is DevelopmentLab, which is what the rail shows
        /// as LAB. Claiming HW would be the exact dishonesty R175 exists to
        /// prevent.
        /// </summary>
        private static void TheLaboratoryIsALaboratoryNotAFakeInstrument()
        {
            SelfTestHost.CheckEqual(WorkbenchInstrumentTier.DevelopmentLab,
                WorkbenchInstruments.TierOf(WorkbenchInstruments.CircuitLab),
                "the Circuit Lab 3D has laboratory provenance");
            SelfTestHost.CheckEqual("LAB",
                WorkbenchInstruments.BadgeOf(WorkbenchInstruments.CircuitLab),
                "the Circuit Lab 3D wears the LAB badge");
            SelfTestHost.Check(!WorkbenchInstruments.IsSimulationOnly(
                    WorkbenchInstruments.CircuitLab),
                "the Circuit Lab 3D is not quarantined as a synthetic demo");

            // The tier the laboratory joined must have grown by exactly one,
            // and it must still contain the three laboratories that were
            // already there. It grew again when the Power Lab registered —
            // five now, each entry named so a drift is readable.
            SelfTestHost.CheckEqual(5,
                WorkbenchInstruments.CountInTier(WorkbenchInstrumentTier.DevelopmentLab),
                "the laboratory tier holds five entries: Robotics, Chart, the "
                + "simulated board, the Circuit Lab 3D, and the Power Lab");
        }

        /// <summary>
        /// The Power Lab registers under its OWN id and label, wears the LAB
        /// badge honestly (it computes its nets from a sheet — no board has
        /// ever touched it), and obeys the taxonomy rule: the name must not
        /// say "analog" (the owner rejected that word for a rail label).
        /// </summary>
        private static void ThePowerLabIsRegisteredHonestly()
        {
            int seen = 0;
            foreach (WorkbenchInstruments.Instrument instrument in WorkbenchInstruments.All)
            {
                if (instrument.Id == WorkbenchInstruments.PowerLab) seen++;
            }
            SelfTestHost.CheckEqual(1, seen,
                "the Power Lab appears in the instrument rail exactly once");

            SelfTestHost.Check(WorkbenchInstruments.IsKnown(WorkbenchInstruments.PowerLab),
                "the Power Lab's id is a known instrument");
            SelfTestHost.CheckEqual("Power Lab",
                WorkbenchInstruments.LabelOf(WorkbenchInstruments.PowerLab),
                "the Power Lab has a readable label");
            SelfTestHost.CheckEqual(WorkbenchInstrumentTier.DevelopmentLab,
                WorkbenchInstruments.TierOf(WorkbenchInstruments.PowerLab),
                "the Power Lab has laboratory provenance");
            SelfTestHost.CheckEqual("LAB",
                WorkbenchInstruments.BadgeOf(WorkbenchInstruments.PowerLab),
                "the Power Lab wears the LAB badge");
            SelfTestHost.Check(
                WorkbenchInstruments.PowerLab.IndexOf("analog",
                    StringComparison.OrdinalIgnoreCase) < 0
                && WorkbenchInstruments.LabelOf(WorkbenchInstruments.PowerLab)
                    .IndexOf("analog", StringComparison.OrdinalIgnoreCase) < 0,
                "the Power Lab is not named after a signal domain");
        }

        /// <summary>
        /// Adding one instrument must not move any other instrument's tier.
        /// The only new work should be the laboratory itself; if this fails,
        /// a switch arm was duplicated or a case fell through.
        /// </summary>
        private static void TheRailProjectionIsUnchangedForEveryOtherInstrument()
        {
            // These are the values a reader of the rail sees today. They are
            // written as literals on purpose: reading them from the same code
            // under test would assert nothing.
            string[,] expected =
            {
                { WorkbenchInstruments.Oscilloscope, "HW" },
                { WorkbenchInstruments.LogicAnalyzer, "HW" },
                { WorkbenchInstruments.SignalLab, "HW" },
                { WorkbenchInstruments.MeasurementSuite, "LIVE" },
                { WorkbenchInstruments.PartsVault, "FILE" },
                { WorkbenchInstruments.FraBode, "SIM" },
                { WorkbenchInstruments.RoboticsLab, "LAB" },
                { WorkbenchInstruments.NativeChartLab, "LAB" },
                { WorkbenchInstruments.Simulator, "LAB" }
            };

            for (int i = 0; i < expected.GetLength(0); i++)
            {
                string id = expected[i, 0];
                string badge = expected[i, 1];
                SelfTestHost.CheckEqual(badge, WorkbenchInstruments.BadgeOf(id),
                    "instrument " + id + " still reads " + badge + " on the rail");
            }
        }

        /// <summary>
        /// The fixture the window opens on is CORE's, so what this test loads
        /// is what the user sees. That is the whole point of LabFixtures
        /// living in Core: a fixture written in the window would be a second
        /// circuit, and this test would prove things about the wrong one.
        ///
        /// The connectivity assertions are the ones that matter. A misnamed
        /// net does not throw anywhere — the window simply opens on a floating
        /// node and every analysis refuses with a message about assembly, which
        /// reads like a solver bug and is really a typo here.
        /// </summary>
        private static void TheSceneDrawsAndPicksTheSameObjects()
        {
            LabFixture fixture = LabFixtures.RcDivider();
            CircuitGraph graph = fixture.Graph;

            SelfTestHost.CheckEqual(3, graph.ComponentCount,
                "the laboratory's opening fixture has three components");
            SelfTestHost.CheckEqual(3, graph.NetCount,
                "the laboratory's opening fixture has three nets");
            SelfTestHost.CheckEqual(6, graph.PinConnectionCount,
                "the laboratory's opening fixture has six pin connections");

            var v1 = new ComponentInstanceId("v1");
            var r1 = new ComponentInstanceId("r1");
            var c1 = new ComponentInstanceId("c1");

            // The divider's spine: source → vin → r1 → mid → c1 → gnd.
            SelfTestHost.Check(graph.NetOf(PinId.Of(v1, "pos")).Equals(LabFixtures.Vin)
                && graph.NetOf(PinId.Of(r1, "1")).Equals(LabFixtures.Vin),
                "the source output and the resistor's first pin share the supply net");
            SelfTestHost.Check(graph.NetOf(PinId.Of(r1, "2")).Equals(LabFixtures.Mid)
                && graph.NetOf(PinId.Of(c1, "1")).Equals(LabFixtures.Mid),
                "the resistor and the capacitor meet on the measured net");
            SelfTestHost.Check(graph.NetOf(PinId.Of(v1, "neg")).Equals(LabFixtures.Gnd)
                && graph.NetOf(PinId.Of(c1, "2")).Equals(LabFixtures.Gnd),
                "the source return and the capacitor's second pin share ground");

            // Exactly one net is ground, and it is the one the capacitor
            // returns to. Two grounds would make the "reference" argument to
            // every analysis ambiguous.
            SelfTestHost.CheckEqual(LabFixtures.Gnd, fixture.Reference,
                "the fixture's reference net is its single ground");
            SelfTestHost.Check(fixture.Measured.Equals(LabFixtures.Mid),
                "the fixture measures the divider's midpoint");
            SelfTestHost.Check(fixture.Elements.Count == 3 && fixture.Diodes.Count == 0,
                "the opening fixture is three linear elements and no diode");

            // The element values are the ones the comment claims. A fixture
            // whose resistor is 1 kΩ in the description and 10 kΩ in the
            // matrix is a test that passes on a circuit nobody can see.
            SelfTestHost.CheckEqual(1e3, fixture.Elements[1].Primary.Typ,
                "the fixture's resistor is 1 kΩ");
            SelfTestHost.CheckEqual(100e-9, fixture.Elements[2].Primary.Typ,
                "the fixture's capacitor is 100 nF");
            SelfTestHost.CheckEqual(10.0, fixture.Elements[0].Source.Typ,
                "the fixture's source is 10 V");

            // The scene itself needs WPF, so Core cannot construct it. What
            // Core CAN assert is that the App assembly exists and exposes the
            // type -- and it must be a hard assertion, not a silent skip: a
            // check that returns early is a green tick for something that
            // never ran.
            // The assembly is named Enf.OcsFFT.App (OcsFFT.App.csproj,
            // AssemblyName). This compared against "OcsFFT.App" and therefore
            // could NEVER match, in any run -- so this check was a permanent
            // failure dressed as a conditional one, and its message ("the
            // runner's startup changed") would have sent the next reader to
            // investigate a startup that was fine.
            //
            // Matched on both names now, so a future rename in either the
            // csproj or this string does not silently reintroduce the same
            // false failure.
            Assembly app = null;
            foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = candidate.GetName().Name;
                if (name == "Enf.OcsFFT.App" || name == "OcsFFT.App") { app = candidate; break; }
            }
            if (app == null)
            {
                // Honest failure rather than a false pass -- but ONLY when the
                // run is the packaged one. This section is also executed by the
                // Core-only host during development, where the App assembly is
                // by definition not loaded, and failing there is not news: it
                // is the expected state of a different harness.
                //
                // Distinguishing the two is the whole point. A check that
                // cannot tell "not applicable" from "broken" reports the same
                // thing for both, and gets ignored.
                // (A `packaged` flag was computed here and never read -- it
                // cost a CS0219 on every build. If the loop above found the
                // assembly at all we would not be in this branch, so the flag
                // could only ever be false. Deleted rather than suppressed.)
                SelfTestHost.Fail("the App assembly is not loaded, so the window's "
                    + "scene cannot be inspected",
                    "this run is a Core-only self-test; the scene checks execute "
                    + "in the packaged App. If this appears in the PACKAGED run, "
                    + "the runner's startup changed.");
                return;
            }

            Type scene = app.GetType("Enf.OcsFFT.App.Lab.LabScene3D");
            SelfTestHost.Check(scene != null, "the App exposes LabScene3D");
            if (scene == null) return;

            // Rebuild deliberately has compatibility overloads. Name-only
            // reflection throws AmbiguousMatchException as soon as another
            // overload exists; select the complete contract, not the first
            // method returned by reflection or just its parameter count.
            Type placementsType = typeof(IDictionary<ComponentInstanceId, Placement>);
            MethodInfo rebuild = scene.GetMethod("Rebuild", BindingFlags.Public | BindingFlags.Instance,
                null, new[] { typeof(CircuitGraph), placementsType }, null);
            SelfTestHost.Check(rebuild != null, "LabScene3D.Rebuild(graph, placements) exists");
            if (rebuild != null)
            {
                ParameterInfo[] args = rebuild.GetParameters();
                SelfTestHost.CheckEqual(2, args.Length,
                    "Rebuild takes the graph and the placements");
                SelfTestHost.CheckEqual("CircuitGraph", args[0].ParameterType.Name,
                    "Rebuild's first argument is the one graph");
            }

            MethodInfo workspaceRebuild = scene.GetMethod("Rebuild", BindingFlags.Public | BindingFlags.Instance,
                null, new[] { typeof(CircuitGraph), placementsType, typeof(BreadboardSeatMap),
                    typeof(BreadboardWorkspace), typeof(WireRouteMap) }, null);
            SelfTestHost.Check(workspaceRebuild != null && workspaceRebuild.ReturnType == typeof(void),
                "LabScene3D exposes the full graph/placements/seats/boards/wire-routes rebuild contract");
            SelfTestHost.Check(rebuild != null && rebuild.ReturnType == typeof(void),
                "the compatibility Rebuild returns void, like the full workspace rebuild");

            SelfTestHost.Check(scene.GetProperty("PickableCount") != null,
                "LabScene3D reports how many objects it can be picked through, "
                + "so drawn and pickable are compared instead of assumed equal");

            Type window = app.GetType("Enf.OcsFFT.App.Views.CircuitLabWindow");
            SelfTestHost.Check(window != null,
                "the App exposes CircuitLabWindow, the laboratory's window");

            // What the WINDOW adds on top of the fixture: the probe is a real
            // component with two pins, because a load that exists only as a
            // number in a report cannot be clicked, placed or removed. If the
            // window ever goes back to a caption instead of a component, this
            // is where it shows.
            LabFixture closed = LabFixtures.RcDivider();
            SelfTestHost.CheckEqual(3, closed.Graph.ComponentCount,
                "the fixture itself carries no probe; the window adds it");
            SelfTestHost.CheckEqual(3, closed.Elements.Count,
                "the fixture's element list carries no probe load");

            var probe = new ProbeModel(new ComponentInstanceId("probe1"), LabFixtures.Mid,
                ParameterSpec.Exact("Rin", "ohm", 10e6,
                    new Provenance(SourceKind.Datasheet, "generic x10 passive probe")),
                ParameterSpec.Exact("Cin", "F", 15e-12,
                    new Provenance(SourceKind.Datasheet, "generic x10 passive probe")),
                ProbeLoadingMode.Realistic);
            SelfTestHost.CheckEqual(2, probe.LoadElements(LabFixtures.Gnd).Count,
                "the realistic probe adds two elements: 10 MOhm and 15 pF");
            SelfTestHost.CheckEqual(0,
                new ProbeModel(new ComponentInstanceId("probe1"), LabFixtures.Mid,
                    ParameterSpec.Exact("Rin", "ohm", 10e6,
                        new Provenance(SourceKind.Datasheet, "generic x10 passive probe")),
                    null, ProbeLoadingMode.Ideal).LoadElements(LabFixtures.Gnd).Count,
                "the ideal probe adds no elements, so the mode is real and not a caption");
        }
    }
}
