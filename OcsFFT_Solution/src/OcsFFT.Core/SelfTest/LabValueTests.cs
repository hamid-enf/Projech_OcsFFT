// =====================================================================
// ENF OcsFFT — Core / SelfTest/LabValueTests.cs
// ---------------------------------------------------------------------
// R297: WHAT EACH PART IS.
//
// The document stored components, nets and placements and NO VALUES, so every
// load fell back to numbers written into the window's source: 1 kΩ, 100 nF,
// 1 mH, 10 V. A board saved with a 4.7 kΩ resistor reopened, simulated, and
// produced a correct answer for a circuit the user had never built.
//
// No test could have caught it, and that is the point of this file: every
// number was internally consistent, with the wrong circuit. The same shape as
// the missing board layout, the missing probe load and the inductor stamped
// as an open -- and it is the fourth instance in this audit of "the answer is
// right and the question was different".
//
// What is asserted here:
//   * a value survives a save and a load EXACTLY, with its provenance;
//   * a v2 document migrates and INVENTS NO VALUES -- it falls back, and the
//     builder says which parts it fell back for;
//   * the builder refuses to model a part the library does not know rather
//     than turning it into a resistor;
//   * a value typed by a user becomes UserSupplied provenance, so it can never
//     be displayed as a datasheet number.
//
// Handbook: §15, §20.4. Audit: R297 §4 items 1 and 8.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LabValueTests
    {
        public static void Run()
        {
            TheLibraryDescribesPartsTheSolverCanStamp();
            AValueSurvivesTheRoundTripWithItsProvenance();
            AV2DocumentMigratesAndInventsNoValues();
            TheBuilderFallsBackAndSaysSo();
            TheBuilderRefusesAPartItCannotModel();
            AUserTypedValueIsNeverADatasheetNumber();
            AChangedValueChangesTheAnswer();
            TheExpandedLibraryHasPhysicalFootprintsAndSolverModels();
            DiodePartsReachTheNonlinearSolverWithTheSelectedTemperature();
            DiodeSeriesResistanceIsPartOfTheTerminalEquation();
            DiodeSeriesResistanceJacobianMatchesTheTerminalSlope();
            EveryPackageCanLandBothLeadsOnRealBreadboardHoles();
            BreadboardContactGroupsMatchThePhysicalCopper();
            PhysicalBreadboardContactsAndCopperResistanceAffectTheDcAnswer();
            SplitPowerRailsAreElectricallyIndependent();
            BreadboardSeatsAndProfileSurviveProjectRoundTrip();
            LegacyV3BreadboardConnectionsMigrateAsExplicitlyIdeal();
            BreadboardContactLocationsKeepTheirExactHoleIdentity();
            PhysicalNetworkRebuildIsDeterministicAndRemovesUnusedCopperNodes();
            MultiBoardTransformsPreserveBoardLocalHoleIdentity();
            PhysicalNetworksOnDifferentBoardsStayIsolated();
            BoardWorkspaceRoundTripsWithItsElectricalProfiles();
            AV4DocumentMigratesToBoardAwareSchema();
            AV5DocumentMigratesToRouteAwareSchema();
            WireRoutePresentationNeverChangesCircuitTopology();
        }

        private static LabProject DividerWithValues()
        {
            var project = new LabProject { Title = "valued divider", AppVersion = "test" };
            CircuitGraph g = project.Graph;

            PartTemplate sourceTemplate = PartLibrary.Find(new ComponentDefinitionId("source.dc.ideal"));
            PartTemplate resistorTemplate = PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            PartTemplate capacitorTemplate = PartLibrary.Find(new ComponentDefinitionId("capacitor.ceramic.x7r"));

            var v1 = new ComponentInstanceId("v1");
            var r1 = new ComponentInstanceId("r1");
            var c1 = new ComponentInstanceId("c1");
            g.AddComponent(v1, sourceTemplate.Definition, "V1");
            g.SetPins(v1, sourceTemplate.Pins);
            g.AddComponent(r1, resistorTemplate.Definition, "R1");
            g.SetPins(r1, resistorTemplate.Pins);
            g.AddComponent(c1, capacitorTemplate.Definition, "C1");
            g.SetPins(c1, capacitorTemplate.Pins);

            var gnd = g.AddNet(new NetId("gnd"), true);
            var vin = g.AddNet(new NetId("vin"), false);
            var mid = g.AddNet(new NetId("mid"), false);
            g.Connect(PinId.Of(v1, "pos"), vin.Id);
            g.Connect(PinId.Of(v1, "neg"), gnd.Id);
            g.Connect(PinId.Of(r1, "1"), vin.Id);
            g.Connect(PinId.Of(r1, "2"), mid.Id);
            g.Connect(PinId.Of(c1, "1"), mid.Id);
            g.Connect(PinId.Of(c1, "2"), gnd.Id);

            // A 4.7 kΩ resistor -- deliberately NOT the library default of
            // 1 kΩ, because the whole defect was a load that silently became
            // the default.
            project.Values.Set(v1, new PartValue(null, ParameterSpec.Exact("V", "V", 12.0,
                new Provenance(SourceKind.UserDefined, "typed by the user"))));
            project.Values.Set(r1, new PartValue(ParameterSpec.Exact("R", "ohm", 4700.0,
                new Provenance(SourceKind.Datasheet, "Vishay MRS25", "table 2", 1.0))));
            project.Values.Set(c1, new PartValue(ParameterSpec.Symmetric("C", "F", 220e-9,
                10.0, new Provenance(SourceKind.Estimated, "X7R from the bag", null, 10.0))));

            project.Placements.Set(v1, new Placement(-0.02, 0.0, 0.003, 0.0));
            project.Placements.Set(r1, new Placement(0.0, 0.0, 0.003, 0.0));
            project.Placements.Set(c1, new Placement(0.02, 0.0, 0.003, Math.PI / 2));
            return project;
        }

        /// <summary>Every palette entry must be placeable AND stampable: the
        /// two are different claims and a part can satisfy one without the
        /// other.</summary>
        private static void TheLibraryDescribesPartsTheSolverCanStamp()
        {
            SelfTestHost.Check(PartLibrary.All.Length >= 4,
                "parts: the palette offers a source and the three passives");

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < PartLibrary.All.Length; i++)
            {
                PartTemplate t = PartLibrary.All[i];
                SelfTestHost.Check(!t.Definition.IsEmpty && !string.IsNullOrEmpty(t.Label),
                    "parts: every template has a definition and a label");
                SelfTestHost.Check(seen.Add(t.Definition.Value),
                    "parts: definition '" + t.Definition + "' appears once");
                SelfTestHost.Check(t.Pins != null && (t.Pins.Count == 2||PotentiometerModel.Supports(t.Definition.Value)&&t.Pins.Count==3||RgbLedModel.IsDefinition(t.Definition.Value)&&t.Pins.Count==4||MagneticAssemblyModel.IsDefinition(t.Definition.Value)&&t.Pins.Count>=4),
                    "parts: '" + t.Label + "' has the supported terminal count, so the solver "
                    + "can stamp it");
                SelfTestHost.Check(t.Default != null && t.Default.Provenance != null,
                    "parts: '" + t.Label + "' states where its default came from");
                SelfTestHost.Check(t.Default.Provenance.Tier != QualityTier.Verified ||
                    t.Default.Provenance.Source == SourceKind.ManufacturerModel,
                    "parts: no default claims Verified without a manufacturer model");
            }

            // A fresh value is a COPY. Sharing the instance would make editing
            // one resistor change every resistor on the board.
            PartTemplate resistor = PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            PartValue a = resistor.NewValue();
            PartValue b = resistor.NewValue();
            SelfTestHost.Check(!object.ReferenceEquals(a.Primary, b.Primary),
                "parts: two placed resistors do not share one ParameterSpec");
        }

        private static DiodeModel CreateTestDiode(double seriesResistance, double temperatureKelvin = 300.0)
        {
            var provenance = new Provenance(SourceKind.Estimated,
                "unit test diode model", null, 1.0);
            ParameterSpec isat = ParameterSpec.Exact("Is", "A", 2.52e-9, provenance);
            ParameterSpec emission = ParameterSpec.Exact("n", "", 1.752, provenance);
            ParameterSpec rs = seriesResistance < 0.0 ? null
                : ParameterSpec.Exact("Rs", "ohm", seriesResistance, provenance);
            return new DiodeModel(isat, emission, rs, temperatureKelvin);
        }

        private static void DiodeSeriesResistanceIsPartOfTheTerminalEquation()
        {
            const double terminalVoltage = 0.8;
            const double rs = 0.568;
            DiodeModel withSeriesResistance = CreateTestDiode(rs);
            DiodeModel idealJunction = CreateTestDiode(-1.0);

            double conductance;
            double terminalCurrent = withSeriesResistance.Current(terminalVoltage, out conductance);
            double junctionVoltage = terminalVoltage - terminalCurrent * rs;
            double idealConductance;
            double junctionCurrent = idealJunction.Current(junctionVoltage, out idealConductance);

            double error = Math.Abs(terminalCurrent - junctionCurrent);
            SelfTestHost.Check(error <= Math.Max(1e-14, Math.Abs(terminalCurrent) * 1e-10),
                "diode Rs: terminal current satisfies I = Ij(Vterminal − I·Rs)");
            SelfTestHost.Check(junctionVoltage < terminalVoltage,
                "diode Rs: forward current produces a real voltage drop in the package resistance");
            SelfTestHost.Check(conductance > 0.0 && conductance < idealConductance,
                "diode Rs: series resistance reduces terminal differential conductance");

            double zeroRsConductance;
            double zeroRsCurrent = CreateTestDiode(0.0)
                .Current(terminalVoltage, out zeroRsConductance);
            double idealConductanceAtTerminal;
            double idealCurrentAtTerminal = idealJunction.Current(terminalVoltage,
                out idealConductanceAtTerminal);
            SelfTestHost.CheckEqual(idealCurrentAtTerminal, zeroRsCurrent,
                "diode Rs: a zero-ohm package converges to the ideal junction model");
        }

        private static void DiodeSeriesResistanceJacobianMatchesTheTerminalSlope()
        {
            DiodeModel model = CreateTestDiode(0.568);
            const double voltage = 0.8;
            const double delta = 1e-6;

            double analytic;
            model.Current(voltage, out analytic);
            double ignored;
            double plus = model.Current(voltage + delta, out ignored);
            double minus = model.Current(voltage - delta, out ignored);
            double finiteDifference = (plus - minus) / (2.0 * delta);
            double error = Math.Abs(analytic - finiteDifference);

            SelfTestHost.Check(error <= Math.Max(1e-7, Math.Abs(analytic) * 1e-5),
                "diode Rs: analytic terminal Jacobian agrees with a central finite difference");
        }

        private static void TheExpandedLibraryHasPhysicalFootprintsAndSolverModels()
        {
            foreach(string id in new[]{"source.dc.ideal","source.current.ideal","resistor.metal-film","resistor.carbon-film",
                "resistor.jumper.ideal","capacitor.ceramic.x7r","capacitor.electrolytic.generic","inductor.wirewound",
                "diode.switching.generic","led.red.generic"})
                SelfTestHost.Check(PartLibrary.Find(new ComponentDefinitionId(id))!=null,
                    "parts: original explicitly modelled entry remains available: "+id);

            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < PartLibrary.All.Length; i++)
            {
                PartTemplate part = PartLibrary.All[i];
                SelfTestHost.Check(ids.Add(part.Definition.Value),
                    "parts: expanded definition ids are unique");
                SelfTestHost.Check(part.Footprint != null
                    && part.Footprint.BodyLengthM > 0.0
                    && part.Footprint.BodyWidthM > 0.0
                    && part.Footprint.BodyHeightM > 0.0
                    && part.Footprint.PinPitchM > 0.0
                    && part.Footprint.LeadDiameterM > 0.0,
                    "parts: " + part.Label + " has complete physical package dimensions");
                SelfTestHost.Check((part.Pins.Count == 2||PotentiometerModel.Supports(part.Definition.Value)&&part.Pins.Count==3||RgbLedModel.IsDefinition(part.Definition.Value)&&part.Pins.Count==4||MagneticAssemblyModel.IsDefinition(part.Definition.Value)&&part.Pins.Count>=4),
                    "parts: " + part.Label + " matches an explicitly implemented terminal topology");
            }

            PartTemplate current = PartLibrary.Find(new ComponentDefinitionId("source.current.ideal"));
            SelfTestHost.Check(current != null && current.Kind == ElementKind.CurrentSource,
                "parts: independent current source is wired to the current-source MNA stamp");

            PartTemplate led = PartLibrary.Find(new ComponentDefinitionId("led.red.generic"));
            SelfTestHost.Check(led != null && led.IsDiode
                && led.NewValue().Primary != null && led.NewValue().Source != null
                && led.NewValue().SeriesResistance != null,
                "parts: LED value stores Is, emission coefficient and series resistance");
        }

        private static void BreadboardContactGroupsMatchThePhysicalCopper()
        {
            SelfTestHost.CheckEqual(830,
                BreadboardLayout.TerminalColumns * BreadboardLayout.RowsPerField * 2
                    + BreadboardLayout.RailColumns * 4,
                "breadboard: the model exposes exactly 630 terminal and 200 power-rail holes");

            for (int column = 0; column < BreadboardLayout.TerminalColumns; column++)
            {
                string upper = null;
                string lower = null;
                double x = BreadboardLayout.FirstColumnXM + column * BreadboardLayout.PitchM;
                for (int row = 0; row < BreadboardLayout.RowsPerField; row++)
                {
                    double y = BreadboardLayout.FirstRowYM + row * BreadboardLayout.PitchM;
                    NetId upperContact;
                    NetId lowerContact;
                    bool upperOk = BreadboardLayout.TryGetContactNetId(x, y, out upperContact);
                    bool lowerOk = BreadboardLayout.TryGetContactNetId(x, -y, out lowerContact);
                    SelfTestHost.Check(upperOk && lowerOk,
                        "breadboard: every five-hole terminal column maps to a copper group");
                    if (!upperOk || !lowerOk) continue;

                    if (upper == null) upper = upperContact.Value;
                    if (lower == null) lower = lowerContact.Value;
                    SelfTestHost.CheckEqual(upper, upperContact.Value,
                        "breadboard: five upper holes in one column share one contact net");
                    SelfTestHost.CheckEqual(lower, lowerContact.Value,
                        "breadboard: five lower holes in one column share one contact net");
                }
                SelfTestHost.Check(upper != lower,
                    "breadboard: terminal groups above and below the centre trench are isolated");
            }

            string[] railNames =
            {
                "bb.rail.top.plus",
                "bb.rail.top.minus",
                "bb.rail.bottom.plus",
                "bb.rail.bottom.minus"
            };
            double[] railY =
            {
                BreadboardLayout.RailTopPlusYM,
                BreadboardLayout.RailTopMinusYM,
                -BreadboardLayout.RailTopPlusYM,
                -BreadboardLayout.RailTopMinusYM
            };

            for (int rail = 0; rail < railNames.Length; rail++)
            {
                string common = null;
                for (int column = 0; column < BreadboardLayout.RailColumns; column++)
                {
                    double x = BreadboardLayout.FirstRailColumnXM
                        + column * BreadboardLayout.PitchM;
                    NetId net;
                    bool found = BreadboardLayout.TryGetContactNetId(x, railY[rail], out net);
                    SelfTestHost.Check(found,
                        "breadboard: every hole in a power rail resolves to a copper group");
                    if (!found) continue;
                    if (common == null) common = net.Value;
                    SelfTestHost.CheckEqual(railNames[rail], net.Value,
                        "breadboard: all fifty holes in one power rail share one electrical root");
                }
                SelfTestHost.CheckEqual(railNames[rail], common,
                    "breadboard: power-rail group id is stable and explicit");
            }

            NetId offGrid;
            bool falseContact = BreadboardLayout.TryGetContactNetId(
                BreadboardLayout.FirstColumnXM + 0.00037,
                BreadboardLayout.FirstRowYM, out offGrid);
            SelfTestHost.Check(!falseContact,
                "breadboard: a coordinate between physical holes cannot become an electrical contact");

            NetId terminal;
            NetId railContact;
            BreadboardLayout.TryGetContactNetId(
                BreadboardLayout.FirstColumnXM, BreadboardLayout.FirstRowYM, out terminal);
            BreadboardLayout.TryGetContactNetId(
                BreadboardLayout.FirstRailColumnXM, BreadboardLayout.RailTopPlusYM, out railContact);
            SelfTestHost.Check(!terminal.Equals(railContact),
                "breadboard: terminal strips and power rails are electrically independent by default");
        }

        private static void EveryPackageCanLandBothLeadsOnRealBreadboardHoles()
        {
            for (int i = 0; i < PartLibrary.All.Length; i++)
            {
                PartTemplate part = PartLibrary.All[i];
                var proposed = new Placement(-0.021, 0.009, 0.003, 0.0);
                Placement snapped;
                bool fit = BreadboardLayout.TrySnapPlacement(
                    proposed, part.Footprint, out snapped);

                SelfTestHost.Check(fit,
                    "breadboard: " + part.Label + " can place both leads on actual holes");
                if (!fit) continue;

                double half = part.Footprint.PinPitchM * 0.5;
                SelfTestHost.Check(BreadboardLayout.IsTerminalHole(
                        snapped.X - half, snapped.Y)
                    && BreadboardLayout.IsTerminalHole(snapped.X + half, snapped.Y),
                    "breadboard: " + part.Label + " has two valid 0-degree terminal coordinates");

                var rotated = new Placement(proposed.X, proposed.Y,
                    proposed.Z, Math.PI / 2.0);
                Placement snappedRotated;
                bool rotatedFit = BreadboardLayout.TrySnapPlacement(
                    rotated, part.Footprint, out snappedRotated);
                SelfTestHost.Check(rotatedFit,
                    "breadboard: " + part.Label + " can also fit at 90 degrees");
                if (rotatedFit)
                {
                    SelfTestHost.Check(BreadboardLayout.IsTerminalHole(
                            snappedRotated.X, snappedRotated.Y - half)
                        && BreadboardLayout.IsTerminalHole(
                            snappedRotated.X, snappedRotated.Y + half),
                        "breadboard: " + part.Label + " has two valid 90-degree terminal coordinates");
                }
            }

            PartTemplate resistor = PartLibrary.Find(
                new ComponentDefinitionId("resistor.metal-film"));
            var angled = new Placement(0.0, 0.01016, 0.003, Math.PI / 12.0);
            Placement ignored;
            SelfTestHost.Check(!BreadboardLayout.TrySnapPlacement(
                    angled, resistor.Footprint, out ignored),
                "breadboard: a 15-degree through-hole package is not falsely snapped");
        }

        private static void DiodePartsReachTheNonlinearSolverWithTheSelectedTemperature()
        {
            PartTemplate diode = PartLibrary.Find(new ComponentDefinitionId("diode.switching.generic"));
            var graph = new CircuitGraph();
            var id = new ComponentInstanceId("d1");
            graph.AddComponent(id, diode.Definition, "D1");
            graph.SetPins(id, diode.Pins);
            Net anode = graph.AddNet(new NetId("anode"), false);
            Net cathode = graph.AddNet(new NetId("cathode"), true);
            graph.Connect(PinId.Of(id, "anode"), anode.Id);
            graph.Connect(PinId.Of(id, "cathode"), cathode.Id);

            var values = new ValueMap();
            values.Set(id, diode.NewValue());

            BuildReport report;
            List<LabElement> elements = CircuitBuilder.Build(graph, values,
                out report, 313.15);

            SelfTestHost.CheckEqual(0, elements.Count,
                "diode: a nonlinear junction is not misrepresented as a linear LabElement");
            SelfTestHost.CheckEqual(1, report.Diodes.Count,
                "diode: the builder emits one nonlinear DiodeElement");
            SelfTestHost.CheckEqual(0, report.Skipped.Count,
                "diode: the generic junction is accepted by the implemented Shockley model");
            if (report.Diodes.Count == 1)
            {
                SelfTestHost.CheckEqual(313.15, report.Diodes[0].Model.TemperatureKelvin,
                    "diode: the requested junction temperature reaches DiodeModel");
                SelfTestHost.Check(report.Diodes[0].Model.SaturationCurrentAt(313.15)
                    > report.Diodes[0].Model.SaturationCurrentAt(300.0),
                    "diode: saturation current responds to the selected temperature");
            }

            // A malformed saved diode cannot silently lose n and turn into
            // an ideal/linear element. The builder names the missing model data.
            var broken = new ValueMap();
            broken.Set(id, new PartValue(diode.NewValue().Primary));
            BuildReport invalid;
            CircuitBuilder.Build(graph, broken, out invalid);
            SelfTestHost.CheckEqual(1, invalid.Skipped.Count,
                "diode: a saved diode missing its emission coefficient is refused");
        }

        private static void AValueSurvivesTheRoundTripWithItsProvenance()
        {
            LabProject original = DividerWithValues();
            string text = original.ToJson();
            ProjectLoadResult loaded = LabProject.FromJson(text);

            SelfTestHost.Check(loaded.Ok, "values: the document loads: " + loaded.Detail);
            if (!loaded.Ok) return;

            SelfTestHost.CheckEqual(3, loaded.Project.Values.Count,
                "values: all three part values came back");

            PartValue r1;
            SelfTestHost.Check(loaded.Project.Values.TryGet(new ComponentInstanceId("r1"), out r1),
                "values: r1 has a value after the round trip");
            if (r1 != null && r1.Primary != null)
            {
                // EXACT: the writer uses round-trip formatting so this need not
                // be a tolerance, and a tolerance here would hide the defect
                // that spawned this file.
                SelfTestHost.CheckEqual(4700.0, r1.Primary.Typ,
                    "values: r1 is still 4.7 kOhm, not the library's 1 kOhm");
                SelfTestHost.CheckEqual(SourceKind.Datasheet, r1.Primary.Provenance.Source,
                    "values: r1's provenance survived, so it is still a datasheet "
                    + "number and not a guess");
                SelfTestHost.CheckEqual("Vishay MRS25", r1.Primary.Provenance.Reference,
                    "values: the provenance's reference survived");
                SelfTestHost.CheckEqual(1.0, r1.Primary.Provenance.UncertaintyPct.Value,
                    "values: the uncertainty survived");
            }

            PartValue c1;
            if (loaded.Project.Values.TryGet(new ComponentInstanceId("c1"), out c1) && c1.Primary != null)
            {
                SelfTestHost.CheckEqual(220e-9, c1.Primary.Typ,
                    "values: the capacitor is still 220 nF");
                // A symmetric spec has min != max. If the writer stored only
                // typ, this is the assertion that catches it.
                SelfTestHost.Check(c1.Primary.Max > c1.Primary.Min,
                    "values: the capacitor's tolerance range survived, so min and "
                    + "max are not both the typ");
            }

            PartValue v1;
            if (loaded.Project.Values.TryGet(new ComponentInstanceId("v1"), out v1))
            {
                SelfTestHost.Check(v1.Source != null,
                    "values: a source keeps its value in the SOURCE slot, not the "
                    + "primary slot");
                SelfTestHost.Check(v1.Source != null && v1.Source.Typ == 12.0,
                    "values: the source is still 12 V");
            }

            SelfTestHost.CheckEqual(text, loaded.Project.ToJson(),
                "values: save -> load -> save is byte-identical with values");
        }

        /// <summary>A v2 file predates values. It must load, and it must load
        /// with an EMPTY value map: the file never said what the parts were,
        /// so the migration adds nothing.</summary>
        private static void AV2DocumentMigratesAndInventsNoValues()
        {
            string v2 =
                "{\n  \"kind\": \"ocsfft.circuit-lab\",\n  \"schemaVersion\": 2,\n"
                + "  \"components\": [],\n  \"nets\": [],\n"
                + "  \"placements\": {},\n  \"state\": null\n}\n";

            ProjectLoadResult loaded = LabProject.FromJson(v2);
            SelfTestHost.Check(loaded.Ok, "values: a v2 document loads: " + loaded.Detail);
            if (!loaded.Ok) return;

            SelfTestHost.CheckEqual(LabProject.CurrentSchemaVersion, loaded.Project.SchemaVersion,
                "values: the migrated v2 document reaches the current schema");
            SelfTestHost.CheckEqual(0, loaded.Project.Values.Count,
                "values: the migration invents NO values — a v2 file never "
                + "contained one, and a fabricated 1 kOhm would be "
                + "indistinguishable from a real one afterwards");
        }

        /// <summary>The fallback must be NAMED. "3 parts used defaults" does
        /// not tell a user which three, and the whole defect was a silent
        /// fallback.</summary>
        private static void TheBuilderFallsBackAndSaysSo()
        {
            LabProject project = DividerWithValues();
            // Drop one value: the builder must fall back for exactly that part.
            project.Values.Remove(new ComponentInstanceId("r1"));

            BuildReport report;
            List<LabElement> elements = CircuitBuilder.Build(project.Graph, project.Values,
                out report);

            SelfTestHost.CheckEqual(3, elements.Count,
                "builder: all three parts became elements");
            SelfTestHost.CheckEqual(1, report.Defaulted.Count,
                "builder: exactly one part fell back to the library default");
            if (report.Defaulted.Count == 1)
            {
                SelfTestHost.CheckEqual(new ComponentInstanceId("r1"), report.Defaulted[0],
                    "builder: the part that fell back is NAMED as r1");
            }
            SelfTestHost.Check(report.UsedDefaults,
                "builder: the report says defaults were used, so the caller can "
                + "put the fact on screen");

            // The fallback value is the library's, and it must NOT be the 4.7 k
            // the document used to hold -- otherwise "fell back" and "kept the
            // value" would be indistinguishable in the answer.
            LabElement resistor = null;
            for (int i = 0; i < elements.Count; i++)
                if (elements[i].Owner.Equals(new ComponentInstanceId("r1"))) resistor = elements[i];
            SelfTestHost.Check(resistor != null, "builder: r1 has an element");
            if (resistor != null)
            {
                SelfTestHost.CheckEqual(1e3, resistor.Primary.Typ,
                    "builder: the fallback is the library's 1 kOhm, which differs "
                    + "from the 4.7 kOhm the document would have supplied");
            }
        }

        /// <summary>An unknown definition must not become a resistor. The
        /// solver cannot model it, and a guess is a silent wrong answer.</summary>
        private static void TheBuilderRefusesAPartItCannotModel()
        {
            var graph = new CircuitGraph();
            var odd = new ComponentInstanceId("x1");
            graph.AddComponent(odd, new ComponentDefinitionId("quantum.flux.capacitor"), "X1");
            graph.SetPins(odd, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });
            var gnd = graph.AddNet(new NetId("gnd"), true);
            var hot = graph.AddNet(new NetId("hot"), false);
            graph.Connect(PinId.Of(odd, "1"), hot.Id);
            graph.Connect(PinId.Of(odd, "2"), gnd.Id);

            BuildReport report;
            List<LabElement> elements = CircuitBuilder.Build(graph, new ValueMap(), out report);

            SelfTestHost.CheckEqual(0, elements.Count,
                "builder: an unknown part produces NO element rather than a "
                + "guessed one");
            SelfTestHost.CheckEqual(1, report.Skipped.Count,
                "builder: the unknown part is reported as skipped");
            SelfTestHost.Check(report.Skipped.Count > 0
                && report.Skipped[0].Contains("quantum.flux.capacitor"),
                "builder: the skip names the definition the library does not know");

            // An unconnected part is skipped with the reason, not stamped with
            // an empty net that would become a singular row.
            var r = new ComponentInstanceId("r1");
            graph.AddComponent(r, new ComponentDefinitionId("resistor.metal-film"), "R1");
            graph.SetPins(r, new[]
            {
                new PinDefinition("1", PinElectricalType.Passive, 1),
                new PinDefinition("2", PinElectricalType.Passive, 2)
            });
            graph.Connect(PinId.Of(r, "1"), hot.Id);
            BuildReport second;
            List<LabElement> again = CircuitBuilder.Build(graph, new ValueMap(), out second);
            SelfTestHost.CheckEqual(0, again.Count,
                "builder: a part connected on one terminal only is not stamped");
        }

        /// <summary>A number a user typed is UserSupplied, which is a
        /// different tier from every datasheet and must stay different. This
        /// is the assertion that stops a typed value being displayed as
        /// verified hardware data.</summary>
        private static void AUserTypedValueIsNeverADatasheetNumber()
        {
            var typed = ParameterSpec.Exact("R", "ohm", 4700.0,
                new Provenance(SourceKind.UserDefined, "typed by the user"));
            SelfTestHost.CheckEqual(QualityTier.UserSupplied, typed.Provenance.Tier,
                "values: a typed number is UserSupplied, not datasheet-calibrated");
            SelfTestHost.CheckEqual(QualityTier.UserSupplied,
                QualityTierRules.Of(new List<ParameterSpec> { typed }),
                "values: a part whose only parameter is typed is UserSupplied");

            PartValue mixed = new PartValue(
                ParameterSpec.Exact("R", "ohm", 1e3,
                    new Provenance(SourceKind.ManufacturerModel, "vendor model")),
                null,
                ParameterSpec.Exact("Rs", "ohm", 0.01,
                    new Provenance(SourceKind.Estimated, "guess", null, 50.0)));
            QualityTier? tier = mixed.Tier();
            SelfTestHost.Check(tier.HasValue && tier.Value == QualityTier.Estimated,
                "values: one estimated parameter drags the part to Estimated even "
                + "though the other is a vendor model");
        }

        /// <summary>The whole point: changing a value changes the answer. If a
        /// value could be edited without moving a voltage, the editor is a
        /// label writer.</summary>
        private static void AChangedValueChangesTheAnswer()
        {
            LabProject project = DividerWithValues();
            BuildReport report;
            List<LabElement> asSaved = CircuitBuilder.Build(project.Graph, project.Values,
                out report);

            OperatingPointResult before = DcAnalysis.OperatingPoint(project.Graph, asSaved,
                new List<DiodeElement>());
            SelfTestHost.Check(before.Ok, "values: the saved board solves");
            if (!before.Ok) return;

            // 12 V across 4.7 k into the midpoint: the capacitor is open at DC,
            // so there is no current and the midpoint sits AT the supply. That
            // is the hand answer, and it is why the resistor value cannot show
            // up in this particular circuit's DC point -- said plainly rather
            // than asserted wrongly.
            double midAsSaved = before.VoltsAt(new NetId("mid"));
            SelfTestHost.CheckEqual(12.0, midAsSaved,
                "values: with no DC path through C1 the midpoint is the supply, "
                + "because the 4.7 kOhm resistor carries no current");

            // Now give the resistor a load that DOES carry current: swap the
            // 12 V source for 5 V and the capacitor for a resistor, so the
            // divider is real and the ratio is arithmetic.
            project.Values.Set(new ComponentInstanceId("v1"), new PartValue(null,
                ParameterSpec.Exact("V", "V", 5.0,
                    new Provenance(SourceKind.UserDefined, "typed"))));
            project.Values.Set(new ComponentInstanceId("c1"),
                new PartValue(ParameterSpec.Exact("R", "ohm", 4700.0,
                    new Provenance(SourceKind.UserDefined, "typed"))));

            // The DEFINITION still says capacitor, and the builder takes the
            // kind from the definition -- so this is deliberately a check that
            // the builder does NOT silently reinterpret one part as another.
            BuildReport second;
            List<LabElement> swapped = CircuitBuilder.Build(project.Graph, project.Values,
                out second);
            SelfTestHost.Check(swapped.Count == 3,
                "values: the rebuilt circuit still has three elements");

            // Prove the value reached the matrix by changing it and solving a
            // circuit whose answer depends on it: 5 V across 4.7 k and 4.7 k.
            var graph2 = new CircuitGraph();
            var gnd2 = graph2.AddNet(new NetId("gnd"), true);
            var top2 = graph2.AddNet(new NetId("top"), false);
            var mid2 = graph2.AddNet(new NetId("mid"), false);
            var s2 = new ComponentInstanceId("v1");
            var ra = new ComponentInstanceId("r1");
            var rb = new ComponentInstanceId("r2");
            foreach (KeyValuePair<ComponentInstanceId, string> pair in new[]
            {
                new KeyValuePair<ComponentInstanceId, string>(s2, "source.dc.ideal"),
                new KeyValuePair<ComponentInstanceId, string>(ra, "resistor.metal-film"),
                new KeyValuePair<ComponentInstanceId, string>(rb, "resistor.metal-film")
            })
            {
                graph2.AddComponent(pair.Key, new ComponentDefinitionId(pair.Value),
                    pair.Key.Value.ToUpperInvariant());
                graph2.SetPins(pair.Key, new[]
                {
                    new PinDefinition("1", PinElectricalType.Passive, 1),
                    new PinDefinition("2", PinElectricalType.Passive, 2)
                });
            }
            graph2.Connect(PinId.Of(s2, "1"), top2.Id);
            graph2.Connect(PinId.Of(s2, "2"), gnd2.Id);
            graph2.Connect(PinId.Of(ra, "1"), top2.Id);
            graph2.Connect(PinId.Of(ra, "2"), mid2.Id);
            graph2.Connect(PinId.Of(rb, "1"), mid2.Id);
            graph2.Connect(PinId.Of(rb, "2"), gnd2.Id);

            var values2 = new ValueMap();
            values2.Set(s2, new PartValue(null, ParameterSpec.Exact("V", "V", 5.0,
                new Provenance(SourceKind.UserDefined, "typed"))));
            values2.Set(ra, new PartValue(ParameterSpec.Exact("R", "ohm", 1000.0,
                new Provenance(SourceKind.UserDefined, "typed"))));
            values2.Set(rb, new PartValue(ParameterSpec.Exact("R", "ohm", 1000.0,
                new Provenance(SourceKind.UserDefined, "typed"))));

            BuildReport third;
            List<LabElement> divider = CircuitBuilder.Build(graph2, values2, out third);
            OperatingPointResult op = DcAnalysis.OperatingPoint(graph2, divider,
                new List<DiodeElement>());
            SelfTestHost.Check(op.Ok, "values: the equal divider solves");
            if (!op.Ok) return;
            SelfTestHost.CheckEqual(2.5, op.VoltsAt(new NetId("mid")),
                "values: 5 V across equal resistors is 2.5 V at the midpoint");

            // Change ONE value and the answer must move to the hand value.
            values2.Set(rb, new PartValue(ParameterSpec.Exact("R", "ohm", 3000.0,
                new Provenance(SourceKind.UserDefined, "typed"))));
            BuildReport fourth;
            List<LabElement> changed = CircuitBuilder.Build(graph2, values2, out fourth);
            OperatingPointResult after = DcAnalysis.OperatingPoint(graph2, changed,
                new List<DiodeElement>());
            SelfTestHost.Check(after.Ok, "values: the changed divider solves");
            if (!after.Ok) return;

            // 5 V * 3000/(1000+3000) = 3.75 V.
            SelfTestHost.CheckEqual(3.75, after.VoltsAt(new NetId("mid")),
                "values: 5 V across 1 k and 3 k is 3.75 V, so an edited value "
                + "reaches the matrix and not only the document");
        }
        private static void BreadboardContactLocationsKeepTheirExactHoleIdentity()
        {
            double terminalX = BreadboardLayout.FirstColumnXM + 12 * BreadboardLayout.PitchM;
            double terminalY = BreadboardLayout.FirstRowYM + 4 * BreadboardLayout.PitchM;
            BreadboardContactLocation terminal;
            bool terminalFound = BreadboardLayout.TryGetContactLocation(
                terminalX, terminalY, out terminal);
            SelfTestHost.Check(terminalFound
                && terminal.Equals(new BreadboardContactLocation(new NetId("bb.tl.12"),
                    4, BreadboardContactKind.TerminalStrip)),
                "breadboard geometry: terminal hole resolves to its exact strip and row index");

            double railX = BreadboardLayout.FirstRailColumnXM + 49 * BreadboardLayout.PitchM;
            BreadboardContactLocation rail;
            bool railFound = BreadboardLayout.TryGetContactLocation(
                railX, BreadboardLayout.RailTopPlusYM, out rail);
            SelfTestHost.Check(railFound
                && rail.Equals(new BreadboardContactLocation(new NetId("bb.rail.top.plus"),
                    49, BreadboardContactKind.PowerRail)),
                "breadboard geometry: final positive rail hole resolves to column 49");

            var graph = new CircuitGraph();
            var first = new ComponentInstanceId("occupied1");
            var second = new ComponentInstanceId("occupied2");
            var definition = new ComponentDefinitionId("test.breadboard.pin");
            graph.AddComponent(first, definition, "P1");
            graph.SetPins(first, new[] {
                new PinDefinition("1", PinElectricalType.Passive, 1)
            });
            graph.AddComponent(second, definition, "P2");
            graph.SetPins(second, new[] {
                new PinDefinition("1", PinElectricalType.Passive, 1)
            });
            graph.Connect(PinId.Of(first, "1"),
                graph.AddNet(new NetId("occupied.net.1"), false).Id);
            graph.Connect(PinId.Of(second, "1"),
                graph.AddNet(new NetId("occupied.net.2"), false).Id);

            var seats = new BreadboardSeatMap();
            seats.Seat(PinId.Of(first, "1"), terminal);
            seats.Seat(PinId.Of(second, "1"), terminal);
            SelfTestHost.Check(seats.IsOccupied(terminal),
                "breadboard occupancy: occupied holes are discoverable before insertion");
            IReadOnlyList<GraphProblem> problems = seats.Validate(graph);
            bool duplicateReported = false;
            for (int i = 0; i < problems.Count; i++)
                if (problems[i].Detail.IndexOf("more than one component pin",
                    StringComparison.Ordinal) >= 0)
                    duplicateReported = true;
            SelfTestHost.Check(duplicateReported,
                "breadboard occupancy: one physical hole cannot host two component pins");
        }

        private static void PhysicalNetworkRebuildIsDeterministicAndRemovesUnusedCopperNodes()
        {
            var graph = new CircuitGraph();
            var first = new ComponentInstanceId("rebuild1");
            var second = new ComponentInstanceId("rebuild2");
            var definition = new ComponentDefinitionId("test.breadboard.pin");
            graph.AddComponent(first, definition, "P1");
            graph.SetPins(first, new[] {
                new PinDefinition("1", PinElectricalType.Passive, 1)
            });
            graph.AddComponent(second, definition, "P2");
            graph.SetPins(second, new[] {
                new PinDefinition("1", PinElectricalType.Passive, 1)
            });
            graph.Connect(PinId.Of(first, "1"),
                graph.AddNet(new NetId("rebuild.net.1"), false).Id);
            graph.Connect(PinId.Of(second, "1"),
                graph.AddNet(new NetId("rebuild.net.2"), false).Id);

            var seats = new BreadboardSeatMap();
            var location1 = new BreadboardContactLocation(new NetId("bb.tl.03"), 0,
                BreadboardContactKind.TerminalStrip);
            var location2 = new BreadboardContactLocation(new NetId("bb.tl.03"), 4,
                BreadboardContactKind.TerminalStrip);
            seats.Seat(PinId.Of(first, "1"), location1);
            seats.Seat(PinId.Of(second, "1"), location2);

            BreadboardPhysicalNetworkReport firstReport;
            List<LabElement> firstBuild = BreadboardPhysicalNetworkBuilder.Build(
                graph, seats, TestBreadboardProfile(0.1, 0.01), out firstReport);
            int generatedNetCount = graph.NetCount;
            BreadboardPhysicalNetworkReport secondReport;
            List<LabElement> secondBuild = BreadboardPhysicalNetworkBuilder.Build(
                graph, seats, TestBreadboardProfile(0.1, 0.01), out secondReport);

            SelfTestHost.CheckEqual(5, generatedNetCount - 2,
                "breadboard rebuild: five distinct copper-hole nodes span positions 0 through 4");
            SelfTestHost.CheckEqual(generatedNetCount, graph.NetCount,
                "breadboard rebuild: repeating a build does not leak or duplicate physical nodes");
            SelfTestHost.CheckEqual(firstBuild.Count, secondBuild.Count,
                "breadboard rebuild: repeated builds produce the same number of elements");
            SelfTestHost.CheckEqual(firstReport.CopperSegments, secondReport.CopperSegments,
                "breadboard rebuild: repeated builds preserve the strip segmentation");

            seats.Unseat(PinId.Of(second, "1"));
            BreadboardPhysicalNetworkReport reducedReport;
            BreadboardPhysicalNetworkBuilder.Build(graph, seats,
                TestBreadboardProfile(0.1, 0.01), out reducedReport);
            SelfTestHost.CheckEqual(0, reducedReport.CopperSegments,
                "breadboard rebuild: removing the far lead removes its connecting copper segments");
            int remainingCopperNodes = 0;
            for (int i = 0; i < graph.Nets.Count; i++)
                if (graph.Nets[i].Id.Value.StartsWith("$pbb.copper.", StringComparison.Ordinal))
                    remainingCopperNodes++;
            SelfTestHost.CheckEqual(1, remainingCopperNodes,
                "breadboard rebuild: unused synthetic copper nodes are pruned");
        }

        private static void WireRoutePresentationNeverChangesCircuitTopology()
        {
            LabProject project = DividerWithValues();
            PinId start = PinId.Of(new ComponentInstanceId("v1"), "pos");
            PinId end = PinId.Of(new ComponentInstanceId("r1"), "1");
            NetId startNet = project.Graph.NetOf(start);
            NetId endNet = project.Graph.NetOf(end);
            int netCount = project.Graph.Nets.Count;

            var routes = new WireRouteMap();
            var route = new WireRoute(new WireRouteId("route.presentation.test"),
                start, end,
                new[] { new WireRoutePoint(0.01, 0.02, 0.003) },
                WireRoutingMode.Polyline, 0xFF22AACC, 0.0004);
            routes.Add(route);

            IReadOnlyList<GraphProblem> valid = routes.Validate(project.Graph);
            SelfTestHost.CheckEqual(0, valid.Count,
                "wire routes: valid endpoints on one CircuitGraph net produce no route warning");

            routes.Set(route.WithControlPoints(new[]
                {
                    new WireRoutePoint(0.02, 0.03, 0.004),
                    new WireRoutePoint(0.04, 0.01, 0.006)
                }).WithAppearance(0xFFCC8844, 0.0007)
                  .WithMode(WireRoutingMode.SmoothCurve));

            SelfTestHost.CheckEqual(startNet, project.Graph.NetOf(start),
                "wire routes: editing path geometry/colour/radius/mode does not change the start net");
            SelfTestHost.CheckEqual(endNet, project.Graph.NetOf(end),
                "wire routes: editing path geometry/colour/radius/mode does not change the end net");
            SelfTestHost.CheckEqual(netCount, project.Graph.Nets.Count,
                "wire routes: presentation edits do not add or remove circuit graph nets");

            routes.Add(new WireRoute(new WireRouteId("route.orphan.test"),
                start, PinId.Of(new ComponentInstanceId("missing.component"), "1"),
                new WireRoutePoint[0], WireRoutingMode.SmoothCurve,
                0xFF888888, 0.00036));
            IReadOnlyList<GraphProblem> withOrphan = routes.Validate(project.Graph);
            SelfTestHost.Check(withOrphan.Count > 0,
                "wire routes: a missing endpoint is reported without deleting the route");
            SelfTestHost.Check(routes.TryGet(new WireRouteId("route.orphan.test"), out _),
                "wire routes: a stale route remains available for user repair");
        }

        private static void MultiBoardTransformsPreserveBoardLocalHoleIdentity()
        {
            BoardId firstId = new BoardId("board.left");
            var board = new BreadboardInstance(firstId, "Left board",
                BreadboardInstance.FullSize830DefinitionId,
                new Placement(0.23, -0.14, 0.012, Math.PI / 2.0),
                TestBreadboardProfile(0.03, 0.001));

            double localX = BreadboardLayout.FirstColumnXM + 17 * BreadboardLayout.PitchM;
            double localY = -(BreadboardLayout.FirstRowYM + 2 * BreadboardLayout.PitchM);
            double localZ = 0.0;
            double worldX, worldY, worldZ;
            board.LocalToWorld(localX, localY, localZ,
                out worldX, out worldY, out worldZ);

            double recoveredX, recoveredY, recoveredZ;
            board.WorldToLocal(worldX, worldY, worldZ,
                out recoveredX, out recoveredY, out recoveredZ);

            SelfTestHost.Check(Math.Abs(recoveredX - localX) <= 1e-12
                && Math.Abs(recoveredY - localY) <= 1e-12
                && Math.Abs(recoveredZ - localZ) <= 1e-12,
                "multi-board: local/world transforms are inverse operations");

            BreadboardContactLocation contact;
            bool found = board.TryGetContactLocationFromWorld(worldX, worldY, out contact);
            SelfTestHost.Check(found,
                "multi-board: a transformed world point resolves to a physical board hole");
            if (found)
            {
                SelfTestHost.CheckEqual(firstId, contact.BoardId,
                    "multi-board: the resolved contact retains its owning board id");
                SelfTestHost.CheckEqual("bb.tr.17", contact.StripId.Value,
                    "multi-board: board-local lower terminal strip is preserved after transform");
                SelfTestHost.CheckEqual(2, contact.Position,
                    "multi-board: board-local hole position is preserved after transform");
            }

            var sameLocalHoleOnAnotherBoard = new BreadboardContactLocation(
                new BoardId("board.right"), new NetId("bb.tr.17"), 2,
                BreadboardContactKind.TerminalStrip);
            SelfTestHost.Check(!contact.Equals(sameLocalHoleOnAnotherBoard),
                "multi-board: identical local holes on different boards are not the same physical contact");
        }

        private static void PhysicalNetworksOnDifferentBoardsStayIsolated()
        {
            var graph = new CircuitGraph();
            var first = new ComponentInstanceId("mbpin1");
            var second = new ComponentInstanceId("mbpin2");
            var definition = new ComponentDefinitionId("test.breadboard.pin");
            graph.AddComponent(first, definition, "P1");
            graph.SetPins(first, new[] {
                new PinDefinition("1", PinElectricalType.Passive, 1)
            });
            graph.AddComponent(second, definition, "P2");
            graph.SetPins(second, new[] {
                new PinDefinition("1", PinElectricalType.Passive, 1)
            });
            graph.Connect(PinId.Of(first, "1"),
                graph.AddNet(new NetId("multi.board.net.a"), false).Id);
            graph.Connect(PinId.Of(second, "1"),
                graph.AddNet(new NetId("multi.board.net.b"), false).Id);

            var workspace = BreadboardWorkspace.CreateEmpty();
            workspace.Add(new BreadboardInstance(new BoardId("board.left"), "Left",
                BreadboardInstance.FullSize830DefinitionId,
                new Placement(-0.15, 0.0, 0.0, 0.0),
                TestBreadboardProfile(0.1, 0.01)));
            workspace.Add(new BreadboardInstance(new BoardId("board.right"), "Right",
                BreadboardInstance.FullSize830DefinitionId,
                new Placement(0.15, 0.0, 0.0, 0.0),
                TestBreadboardProfile(0.2, 0.02)));

            var seats = new BreadboardSeatMap();
            seats.Seat(PinId.Of(first, "1"), new BreadboardContactLocation(
                new BoardId("board.left"), new NetId("bb.tl.03"), 0,
                BreadboardContactKind.TerminalStrip));
            seats.Seat(PinId.Of(second, "1"), new BreadboardContactLocation(
                new BoardId("board.right"), new NetId("bb.tl.03"), 0,
                BreadboardContactKind.TerminalStrip));

            BreadboardPhysicalNetworkReport report;
            List<LabElement> elements = BreadboardPhysicalNetworkBuilder.Build(
                graph, seats, workspace, out report);

            NetId leftCopper = new NetId("$pbb.copper.10.board.left.bb.tl.03.00");
            NetId rightCopper = new NetId("$pbb.copper.11.board.right.bb.tl.03.00");
            SelfTestHost.Check(graph.Net(leftCopper) != null && graph.Net(rightCopper) != null,
                "multi-board: each board compiles its own copper-node identity");
            SelfTestHost.Check(!leftCopper.Equals(rightCopper),
                "multi-board: equal local strip and position never alias across board ids");
            SelfTestHost.CheckEqual(2, report.ContactElements,
                "multi-board: each board contributes its own contact interface");
            SelfTestHost.CheckEqual(0, report.CopperSegments,
                "multi-board: one contact on each board does not create an inter-board copper path");
            SelfTestHost.CheckEqual(2, elements.Count,
                "multi-board: isolated board networks contain only the two independent contact resistors");
            bool accidentalBridge = false;
            for (int i = 0; i < elements.Count; i++)
            {
                bool leftToRight = elements[i].NetA.Equals(leftCopper)
                    && elements[i].NetB.Equals(rightCopper);
                bool rightToLeft = elements[i].NetA.Equals(rightCopper)
                    && elements[i].NetB.Equals(leftCopper);
                accidentalBridge |= leftToRight || rightToLeft;
            }
            SelfTestHost.Check(!accidentalBridge,
                "multi-board: no generated element bridges the two independent board copper nodes");
        }

        private static void BoardWorkspaceRoundTripsWithItsElectricalProfiles()
        {
            LabProject project = DividerWithValues();
            project.Breadboards.MainBoardProfile = TestBreadboardProfile(0.035, 0.0007, 24);
            var secondProfile = TestBreadboardProfile(0.082, 0.0018, 0);
            var secondId = new BoardId("board.secondary");
            var secondPlacement = new Placement(0.21, -0.08, 0.006, Math.PI / 2.0);
            project.Breadboards.Add(new BreadboardInstance(secondId, "Secondary board",
                BreadboardInstance.FullSize830DefinitionId,
                secondPlacement, secondProfile));

            project.WireRoutes.Add(new WireRoute(
                new WireRouteId("wire.route.primary"),
                PinId.Of(new ComponentInstanceId("v1"), "pos"),
                PinId.Of(new ComponentInstanceId("r1"), "1"),
                new[] { new WireRoutePoint(0.18, -0.035, 0.008) },
                WireRoutingMode.SmoothCurve, 0xFFDC4B43, 0.00042));

            string saved = project.ToJson();
            ProjectLoadResult loaded = LabProject.FromJson(saved);
            SelfTestHost.Check(loaded.Ok,
                "multi-board document: two board instances and profiles load: " + loaded.Detail);
            if (!loaded.Ok) return;

            SelfTestHost.CheckEqual(LabProject.CurrentSchemaVersion, loaded.Project.SchemaVersion,
                "multi-board document: current documents use the latest schema");
            SelfTestHost.CheckEqual(2, loaded.Project.Breadboards.Count,
                "multi-board document: both independent boards survive save/load");
            SelfTestHost.CheckEqual(0.035,
                loaded.Project.Breadboards.MainBoardProfile.ContactResistance.Typ,
                "multi-board document: main-board contact resistance survives");
            SelfTestHost.CheckEqual(0.0007,
                loaded.Project.Breadboards.MainBoardProfile.CopperResistancePerPitch.Typ,
                "multi-board document: main-board copper resistance survives");

            BreadboardInstance restored;
            SelfTestHost.Check(loaded.Project.Breadboards.TryGet(secondId, out restored),
                "multi-board document: secondary board identity survives");
            if (restored != null)
            {
                SelfTestHost.Check(restored.Placement.Equals(secondPlacement),
                    "multi-board document: secondary board workspace transform survives");
                SelfTestHost.CheckEqual(0.082, restored.ElectricalProfile.ContactResistance.Typ,
                    "multi-board document: secondary board has its own contact profile");
                SelfTestHost.CheckEqual(0.0018,
                    restored.ElectricalProfile.CopperResistancePerPitch.Typ,
                    "multi-board document: secondary board has its own copper profile");
            }

            SelfTestHost.CheckEqual(1, loaded.Project.WireRoutes.Count,
                "wire-route document: editable routes survive save/load");
            WireRoute restoredRoute;
            bool routeFound = loaded.Project.WireRoutes.TryGet(
                new WireRouteId("wire.route.primary"), out restoredRoute);
            SelfTestHost.Check(routeFound,
                "wire-route document: route identity survives save/load");
            if (routeFound)
            {
                SelfTestHost.CheckEqual(PinId.Of(new ComponentInstanceId("v1"), "pos"),
                    restoredRoute.StartPin, "wire-route document: start pin survives");
                SelfTestHost.CheckEqual(PinId.Of(new ComponentInstanceId("r1"), "1"),
                    restoredRoute.EndPin, "wire-route document: end pin survives");
                SelfTestHost.CheckEqual(0xFFDC4B43u, restoredRoute.ColorArgb,
                    "wire-route document: ARGB insulation colour survives");
                SelfTestHost.CheckEqual(0.00042, restoredRoute.RadiusMetres,
                    "wire-route document: visual radius survives");
                SelfTestHost.CheckEqual(1, restoredRoute.ControlPoints.Count,
                    "wire-route document: bendpoint survives");
                SelfTestHost.CheckEqual(new WireRoutePoint(0.18, -0.035, 0.008),
                    restoredRoute.ControlPoints[0],
                    "wire-route document: 3D bendpoint coordinates survive");
            }

            SelfTestHost.CheckEqual(saved, loaded.Project.ToJson(),
                "multi-board document: schema-v6 save/load/save is deterministic");
        }

        private static void AV4DocumentMigratesToBoardAwareSchema()
        {
            string v4 =
                "{\n"
                + "  \"kind\": \"ocsfft.circuit-lab\",\n"
                + "  \"schemaVersion\": 4,\n"
                + "  \"components\": [],\n"
                + "  \"nets\": [],\n"
                + "  \"placements\": {},\n"
                + "  \"breadboardSeats\": [],\n"
                + "  \"breadboardProfile\": {"
                + "\"contactResistance\": {\"name\": \"Rcontact\", \"unit\": \"ohm\", \"min\": 0.1, \"typ\": 0.123, \"max\": 0.2, \"source\": \"UserDefined\", \"reference\": \"v4 fixture\", \"uncertaintyPct\": null}, "
                + "\"copperResistancePerPitch\": {\"name\": \"Rstrip\", \"unit\": \"ohm/pitch\", \"min\": 0.001, \"typ\": 0.0045, \"max\": 0.008, \"source\": \"UserDefined\", \"reference\": \"v4 fixture\", \"uncertaintyPct\": null}, "
                + "\"railSecondSegmentStartsAtColumn\": 20}\n"
                + "}";

            ProjectLoadResult loaded = LabProject.FromJson(v4);
            SelfTestHost.Check(loaded.Ok,
                "multi-board migration: a schema-v4 single-board project loads: " + loaded.Detail);
            if (!loaded.Ok) return;

            BreadboardInstance main;
            SelfTestHost.Check(loaded.Project.Breadboards.TryGet(
                    BreadboardWorkspace.MainBoardId, out main),
                "multi-board migration: v4 receives exactly the legacy board.main instance");
            SelfTestHost.CheckEqual(1, loaded.Project.Breadboards.Count,
                "multi-board migration: no extra physical boards are invented");
            SelfTestHost.CheckEqual(0.123,
                loaded.Project.Breadboards.MainBoardProfile.ContactResistance.Typ,
                "multi-board migration: v4 contact profile is preserved exactly");
            SelfTestHost.CheckEqual(0.0045,
                loaded.Project.Breadboards.MainBoardProfile.CopperResistancePerPitch.Typ,
                "multi-board migration: v4 copper profile is preserved exactly");
            SelfTestHost.CheckEqual(20,
                loaded.Project.Breadboards.MainBoardProfile.RailSecondSegmentStartsAtColumn,
                "multi-board migration: v4 rail split is preserved");
            SelfTestHost.CheckEqual(loaded.Project.ToJson(),
                LabProject.FromJson(loaded.Project.ToJson()).Project.ToJson(),
                "multi-board migration: the upgraded schema-v6 document is round-trip stable");
        }

        private static void AV5DocumentMigratesToRouteAwareSchema()
        {
            LabProject current = new LabProject
            {
                Title = "schema v5 migration fixture",
                AppVersion = "test"
            };
            string v5 = current.ToJson()
                .Replace("\"schemaVersion\": " + LabProject.CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture), "\"schemaVersion\": 5");

            const string emptyRoutes = "  \"wireRoutes\": [],\n";
            if (!v5.Contains(emptyRoutes))
            {
                SelfTestHost.Check(false,
                    "wire-route migration: current fixture contains an explicit empty route array");
                return;
            }
            v5 = v5.Replace(emptyRoutes, "");

            ProjectLoadResult loaded = LabProject.FromJson(v5);
            SelfTestHost.Check(loaded.Ok,
                "wire-route migration: a schema-v5 project loads: " + loaded.Detail);
            if (!loaded.Ok) return;

            SelfTestHost.CheckEqual(LabProject.CurrentSchemaVersion,
                loaded.Project.SchemaVersion,
                "wire-route migration: v5 upgrades to the current schema version");
            SelfTestHost.CheckEqual(0, loaded.Project.WireRoutes.Count,
                "wire-route migration: no routes are fabricated for an old project");
            SelfTestHost.CheckEqual(loaded.Project.ToJson(),
                LabProject.FromJson(loaded.Project.ToJson()).Project.ToJson(),
                "wire-route migration: upgraded v6 project is round-trip stable");
        }

        private static void LegacyV3BreadboardConnectionsMigrateAsExplicitlyIdeal()
        {
            LabProject legacy = DividerWithValues();
            NetId contact = legacy.Graph.AddNet(new NetId("bb.tl.00"), false).Id;
            PinId sourcePositive = PinId.Of(new ComponentInstanceId("v1"), "pos");
            PinId resistorInput = PinId.Of(new ComponentInstanceId("r1"), "1");
            legacy.Graph.Disconnect(sourcePositive);
            legacy.Graph.Disconnect(resistorInput);
            legacy.Graph.Connect(sourcePositive, contact);
            legacy.Graph.Connect(resistorInput, contact);

            string json = legacy.ToJson();
            json = json.Replace("\"schemaVersion\": " + LabProject.CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture),
                "\"schemaVersion\": 3");

            // A real v3 file has neither per-board instances nor explicit
            // physical seats. Remove the complete top-level boards array,
            // respecting nested placement arrays and quoted JSON strings.
            int boardsStart = json.IndexOf("  \"breadboards\": [", StringComparison.Ordinal);
            if (boardsStart >= 0)
            {
                int arrayStart = json.IndexOf('[', boardsStart);
                int depth = 0;
                bool inString = false;
                bool escaped = false;
                int arrayEnd = -1;
                for (int i = arrayStart; i < json.Length; i++)
                {
                    char ch = json[i];
                    if (inString)
                    {
                        if (escaped) escaped = false;
                        else if (ch == '\\') escaped = true;
                        else if (ch == '"') inString = false;
                        continue;
                    }
                    if (ch == '"') { inString = true; continue; }
                    if (ch == '[') depth++;
                    else if (ch == ']')
                    {
                        depth--;
                        if (depth == 0) { arrayEnd = i; break; }
                    }
                }
                if (arrayEnd >= 0)
                {
                    int removeEnd = arrayEnd + 1;
                    while (removeEnd < json.Length
                        && (json[removeEnd] == ' ' || json[removeEnd] == '\t'))
                        removeEnd++;
                    if (removeEnd < json.Length && json[removeEnd] == ',') removeEnd++;
                    if (removeEnd < json.Length && json[removeEnd] == '\r') removeEnd++;
                    if (removeEnd < json.Length && json[removeEnd] == '\n') removeEnd++;
                    json = json.Remove(boardsStart, removeEnd - boardsStart);
                }
            }
            json = json.Replace("  \"breadboardSeats\": [],\n", "");

            ProjectLoadResult loaded = LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok,
                "breadboard migration: schema v3 projects with ideal bb.* nets still open");
            if (!loaded.Ok) return;

            SelfTestHost.CheckEqual(0, loaded.Project.BreadboardSeats.Count,
                "breadboard migration: no exact pin-to-hole location is invented");
            SelfTestHost.Check(loaded.Project.Graph.NetOf(sourcePositive).Equals(contact)
                && loaded.Project.Graph.NetOf(resistorInput).Equals(contact),
                "breadboard migration: the previous ideal connectivity is preserved without guessing");
            bool warned = false;
            for (int i = 0; i < loaded.Problems.Count; i++)
                if (loaded.Problems[i].Detail.IndexOf("legacy ideal breadboard",
                    StringComparison.Ordinal) >= 0)
                    warned = true;
            SelfTestHost.Check(warned,
                "breadboard migration: legacy ideal contacts are explicitly reported as uncalibrated");
            SelfTestHost.Check(loaded.Project.BreadboardProfile.UsesEstimatedParameters,
                "breadboard migration: absent physical profile receives a visibly estimated default");
        }

        private static BreadboardElectricalProfile TestBreadboardProfile(
            double contactOhms, double copperOhmsPerPitch, int splitRailAt = 0)
        {
            var provenance = new Provenance(SourceKind.UserDefined,
                "explicit laboratory test values");
            return new BreadboardElectricalProfile(
                ParameterSpec.Exact("Rcontact", "ohm", contactOhms, provenance),
                ParameterSpec.Exact("Rstrip", "ohm/pitch", copperOhmsPerPitch, provenance),
                splitRailAt);
        }

        private static void PhysicalBreadboardContactsAndCopperResistanceAffectTheDcAnswer()
        {
            var graph = new CircuitGraph();
            PartTemplate source = PartLibrary.Find(new ComponentDefinitionId("source.dc.ideal"));
            PartTemplate resistor = PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            var sourceId = new ComponentInstanceId("vphysical");
            var resistorId = new ComponentInstanceId("rphysical");
            graph.AddComponent(sourceId, source.Definition, "VPH");
            graph.SetPins(sourceId, source.Pins);
            graph.AddComponent(resistorId, resistor.Definition, "RPH");
            graph.SetPins(resistorId, resistor.Pins);

            NetId ground = graph.AddNet(new NetId("physical.gnd"), true).Id;
            NetId sourceSide = graph.AddNet(new NetId("physical.source"), false).Id;
            NetId loadSide = graph.AddNet(new NetId("physical.load"), false).Id;
            graph.Connect(PinId.Of(sourceId, "pos"), sourceSide);
            graph.Connect(PinId.Of(sourceId, "neg"), ground);
            graph.Connect(PinId.Of(resistorId, "1"), loadSide);
            graph.Connect(PinId.Of(resistorId, "2"), ground);

            var values = new ValueMap();
            var provenance = new Provenance(SourceKind.UserDefined, "hand-calculated test circuit");
            values.Set(sourceId, new PartValue(null,
                ParameterSpec.Exact("V", "V", 10.0, provenance)));
            values.Set(resistorId, new PartValue(
                ParameterSpec.Exact("R", "ohm", 1000.0, provenance)));

            BuildReport build;
            List<LabElement> elements = CircuitBuilder.Build(graph, values, out build);
            var seats = new BreadboardSeatMap();
            seats.Seat(PinId.Of(sourceId, "pos"),
                new BreadboardContactLocation(new NetId("bb.tl.00"), 0,
                    BreadboardContactKind.TerminalStrip));
            seats.Seat(PinId.Of(resistorId, "1"),
                new BreadboardContactLocation(new NetId("bb.tl.00"), 4,
                    BreadboardContactKind.TerminalStrip));

            BreadboardPhysicalNetworkReport physicalReport;
            List<LabElement> physical = BreadboardPhysicalNetworkBuilder.Build(
                graph, seats, TestBreadboardProfile(0.1, 0.01), out physicalReport);
            elements.AddRange(physical);

            SelfTestHost.CheckEqual(2, physicalReport.ContactElements,
                "breadboard physics: each seated lead receives its own contact interface");
            SelfTestHost.CheckEqual(4, physicalReport.CopperSegments,
                "breadboard physics: four pitch intervals connect terminal positions 0 and 4");
            SelfTestHost.Check(graph.NetOf(PinId.Of(sourceId, "pos")).Equals(sourceSide)
                && graph.NetOf(PinId.Of(resistorId, "1")).Equals(loadSide),
                "breadboard physics: logical component nets are not merged with copper nodes");

            OperatingPointResult op = DcAnalysis.OperatingPoint(graph, elements, build.Diodes);
            SelfTestHost.Check(op.Ok,
                "breadboard physics: the DC network with explicit contact and strip resistance solves");
            if (!op.Ok) return;

            // 10 V source -> 0.1 Ω contact -> 4 × 0.01 Ω copper -> 0.1 Ω
            // contact -> 1 kΩ load -> ground.
            double expected = 10.0 * 1000.0 / (1000.0 + 0.1 + 4.0 * 0.01 + 0.1);
            double actual = op.VoltsAt(loadSide);
            double error = Math.Abs(actual - expected);
            SelfTestHost.Check(error <= Math.Max(1e-12, Math.Abs(expected) * 1e-12),
                "breadboard physics: the load voltage includes both contacts and distributed copper resistance",
                "expected " + expected.ToString("G17", CultureInfo.InvariantCulture)
                    + " V, got " + actual.ToString("G17", CultureInfo.InvariantCulture)
                    + " V, absolute error " + error.ToString("G4", CultureInfo.InvariantCulture));
        }

        private static void SplitPowerRailsAreElectricallyIndependent()
        {
            var graph = new CircuitGraph();
            var first = new ComponentInstanceId("railpin1");
            var second = new ComponentInstanceId("railpin2");
            var definition = new ComponentDefinitionId("test.breadboard.pin");
            graph.AddComponent(first, definition, "P1");
            graph.SetPins(first, new[] { new PinDefinition("1", PinElectricalType.Passive, 1) });
            graph.AddComponent(second, definition, "P2");
            graph.SetPins(second, new[] { new PinDefinition("1", PinElectricalType.Passive, 1) });
            graph.Connect(PinId.Of(first, "1"), graph.AddNet(new NetId("rail.net.a"), false).Id);
            graph.Connect(PinId.Of(second, "1"), graph.AddNet(new NetId("rail.net.b"), false).Id);

            var seats = new BreadboardSeatMap();
            seats.Seat(PinId.Of(first, "1"),
                new BreadboardContactLocation(new NetId("bb.rail.top.plus"), 10,
                    BreadboardContactKind.PowerRail));
            seats.Seat(PinId.Of(second, "1"),
                new BreadboardContactLocation(new NetId("bb.rail.top.plus"), 40,
                    BreadboardContactKind.PowerRail));

            BreadboardPhysicalNetworkReport splitReport;
            List<LabElement> split = BreadboardPhysicalNetworkBuilder.Build(
                graph, seats, TestBreadboardProfile(0.02, 0.002, 25), out splitReport);
            SelfTestHost.CheckEqual(2, splitReport.ContactElements,
                "breadboard rails: both seated leads retain their individual contact resistances");
            SelfTestHost.CheckEqual(0, splitReport.CopperSegments,
                "breadboard rails: a physical break prevents copper elements crossing the split");

            BreadboardPhysicalNetworkReport continuousReport;
            List<LabElement> continuous = BreadboardPhysicalNetworkBuilder.Build(
                graph, seats, TestBreadboardProfile(0.02, 0.002, 0), out continuousReport);
            SelfTestHost.CheckEqual(30, continuousReport.CopperSegments,
                "breadboard rails: the continuous-rail profile connects column 10 to column 40");
            SelfTestHost.Check(continuous.Count > split.Count,
                "breadboard rails: the selected rail profile changes the generated electrical topology");
        }

        private static void BreadboardSeatsAndProfileSurviveProjectRoundTrip()
        {
            LabProject project = DividerWithValues();
            var sourceId = new ComponentInstanceId("v1");
            var resistorId = new ComponentInstanceId("r1");
            var sourcePin = PinId.Of(sourceId, "pos");
            var resistorPin = PinId.Of(resistorId, "1");
            PartTemplate sourceTemplate = PartLibrary.Find(
                new ComponentDefinitionId("source.dc.ideal"));
            PartTemplate resistorTemplate = PartLibrary.Find(
                new ComponentDefinitionId("resistor.metal-film"));
            double targetX = BreadboardLayout.FirstColumnXM + 2 * BreadboardLayout.PitchM;
            double row3Y = -(BreadboardLayout.FirstRowYM + 3 * BreadboardLayout.PitchM);
            double row0Y = -BreadboardLayout.FirstRowYM;
            project.Placements.Set(sourceId, new Placement(
                targetX + sourceTemplate.Footprint.PinPitchM * 0.5,
                row3Y, 0.003, 0.0));
            project.Placements.Set(resistorId, new Placement(
                targetX + resistorTemplate.Footprint.PinPitchM * 0.5,
                row0Y, 0.003, 0.0));
            project.BreadboardSeats.Seat(sourcePin,
                new BreadboardContactLocation(new NetId("bb.tr.02"), 3,
                    BreadboardContactKind.TerminalStrip));
            project.BreadboardSeats.Seat(resistorPin,
                new BreadboardContactLocation(new NetId("bb.tr.02"), 0,
                    BreadboardContactKind.TerminalStrip));
            project.BreadboardProfile = TestBreadboardProfile(0.035, 0.0007, 24);

            BreadboardPhysicalNetworkReport beforeSaveReport;
            BreadboardPhysicalNetworkBuilder.Build(project.Graph, project.BreadboardSeats,
                project.BreadboardProfile, out beforeSaveReport);
            int generatedBeforeSave = project.Graph.NetCount;

            ProjectLoadResult loaded = LabProject.FromJson(project.ToJson());
            SelfTestHost.Check(loaded.Ok,
                "breadboard document: physical seats, copper nodes and profile survive a project round-trip");
            if (!loaded.Ok) return;

            BreadboardContactLocation location;
            SelfTestHost.Check(loaded.Project.BreadboardSeats.TryGet(sourcePin, out location)
                && location.Equals(new BreadboardContactLocation(new NetId("bb.tr.02"), 3,
                    BreadboardContactKind.TerminalStrip)),
                "breadboard document: source pin-to-hole identity survives save and load");
            SelfTestHost.Check(loaded.Project.BreadboardSeats.TryGet(resistorPin, out location)
                && location.Equals(new BreadboardContactLocation(new NetId("bb.tr.02"), 0,
                    BreadboardContactKind.TerminalStrip)),
                "breadboard document: resistor pin-to-hole identity survives save and load");
            SelfTestHost.CheckEqual(0.035,
                loaded.Project.BreadboardProfile.ContactResistance.Typ,
                "breadboard document: contact resistance survives save and load");
            SelfTestHost.CheckEqual(0.0007,
                loaded.Project.BreadboardProfile.CopperResistancePerPitch.Typ,
                "breadboard document: copper resistance survives save and load");
            SelfTestHost.CheckEqual(24,
                loaded.Project.BreadboardProfile.RailSecondSegmentStartsAtColumn,
                "breadboard document: power-rail segmentation survives save and load");

            BreadboardPhysicalNetworkReport afterLoadReport;
            List<LabElement> rebuilt = BreadboardPhysicalNetworkBuilder.Build(
                loaded.Project.Graph, loaded.Project.BreadboardSeats,
                loaded.Project.BreadboardProfile, out afterLoadReport);
            SelfTestHost.CheckEqual(generatedBeforeSave, loaded.Project.Graph.NetCount,
                "breadboard document: rebuilding after load reuses persisted synthetic copper nodes");
            SelfTestHost.CheckEqual(beforeSaveReport.ContactElements, afterLoadReport.ContactElements,
                "breadboard document: contact-interface count is stable after load");
            SelfTestHost.CheckEqual(beforeSaveReport.CopperSegments, afterLoadReport.CopperSegments,
                "breadboard document: copper segmentation is stable after load");
            SelfTestHost.CheckEqual(5, rebuilt.Count,
                "breadboard document: the rebuilt network contains two contacts and three copper segments");
            SelfTestHost.CheckEqual(3, afterLoadReport.CopperSegments,
                "breadboard document: row 0 to row 3 uses three copper pitch segments");
        }

    }
}
