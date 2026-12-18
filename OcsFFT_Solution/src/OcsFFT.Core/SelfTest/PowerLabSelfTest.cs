// =====================================================================
// ENF OcsFFT — Core / SelfTest / PowerLabSelfTest.cs
// ---------------------------------------------------------------------
// The Power Lab's own battery: catalog integrity, placement/designator
// law, the mirror+rotate transform, netlist computation (which pins
// share a net — not merely how many nets exist), honest warnings for
// parts that cannot be netlisted yet, and the document round-trip.
//
// These tests are the phase-1 acceptance spine from the requirements
// doc (§8 items 4 and 6, reduced to what the engine-less build can
// prove): the sheet, the catalog and the netlist must be RIGHT before
// any window pixel is drawn on top of them.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.PowerLab;

namespace Enf.OcsFFT.Core
{
    internal static class PowerLabSelfTest
    {
        public static void Run()
        {
            CatalogueIsCompleteAndPinned();
            PlacementAllocatesDesignators();
            RotationAndMirrorTransformPins();
            RcDividerNetlistsWithGroundAsNodeZero();
            NetLabelsNameFloatingNetsHonestly();
            UnsupportedPartsWarnInsteadOfSilence();
            DocumentRoundTripsAsJson();
            AnalysisDirectivesAreExact();
        }

        // -------------------------------------------------------------- 1

        private static void CatalogueIsCompleteAndPinned()
        {
            SelfTestHost.CheckEqual(16, PowerLabLibrary.All.Length,
                "the Power Lab ships sixteen initial parts");
            SelfTestHost.CheckEqual(5, PowerLabLibrary.Categories.Length,
                "the library has five categories");

            LibraryPart resistor = PowerLabLibrary.Find("resistor");
            SelfTestHost.Check(resistor != null, "the resistor is in the catalog");
            SelfTestHost.CheckEqual(2, resistor.Pins.Length,
                "the resistor has two pins");
            SelfTestHost.CheckEqual(-3.0, resistor.Pins[0].Dx,
                "resistor pin 1 sits three cells left of the origin");
            SelfTestHost.Check(resistor.SpiceTemplate != null
                && resistor.SpiceTemplate.StartsWith("R{ref}", StringComparison.Ordinal),
                "the resistor carries an R-element template");

            SelfTestHost.CheckEqual(3, PowerLabLibrary.Find("opamp").Pins.Length,
                "the op-amp has three pins");
            SelfTestHost.CheckEqual(4, PowerLabLibrary.Find("transformer").Pins.Length,
                "the transformer has four pins");
            SelfTestHost.CheckEqual(4, PowerLabLibrary.Find("nmos").Pins.Length,
                "the MOSFET has four pins (D G S B)");

            LibraryPart gnd = PowerLabLibrary.Find("gnd");
            SelfTestHost.Check(gnd.EmitsNothing, "ground emits no element line");
            SelfTestHost.CheckEqual(PinElectricalType.Ground, gnd.Pins[0].Type,
                "the ground pin is typed Ground");

            LibraryPart transformer = PowerLabLibrary.Find("transformer");
            SelfTestHost.Check(transformer.SpiceTemplate == null
                && !string.IsNullOrEmpty(transformer.UnsupportedReason),
                "the transformer refuses to invent a netlist line and says why");

            // Whole-catalogue invariants: unique ids, a designator, a symbol,
            // at least one pin, and pin offsets that are whole cells (a
            // half-cell pin cannot be wired on the integer grid).
            bool idsUnique = true, wellFormed = true, wholeCells = true;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < PowerLabLibrary.All.Length; i++)
            {
                LibraryPart part = PowerLabLibrary.All[i];
                if (!seen.Add(part.Id)) idsUnique = false;
                if (string.IsNullOrEmpty(part.Designator) || part.Symbol == null
                    || part.Symbol.Length == 0 || part.Pins == null
                    || part.Pins.Length == 0 || string.IsNullOrEmpty(part.Category))
                    wellFormed = false;
                for (int p = 0; p < part.Pins.Length; p++)
                {
                    if (part.Pins[p].Dx != Math.Floor(part.Pins[p].Dx)
                        || part.Pins[p].Dy != Math.Floor(part.Pins[p].Dy))
                        wholeCells = false;
                }
            }
            SelfTestHost.Check(idsUnique, "part ids are unique");
            SelfTestHost.Check(wellFormed,
                "every part has a designator, a symbol and pins");
            SelfTestHost.Check(wholeCells,
                "every pin offset is a whole cell (wires meet pins exactly)");

            bool knownCategory = true;
            for (int i = 0; i < PowerLabLibrary.All.Length; i++)
            {
                bool found = false;
                for (int c = 0; c < PowerLabLibrary.Categories.Length; c++)
                {
                    if (PowerLabLibrary.Categories[c] == PowerLabLibrary.All[i].Category)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) knownCategory = false;
            }
            SelfTestHost.Check(knownCategory,
                "every part sits in one of the five palette categories");
        }

        // -------------------------------------------------------------- 2

        private static void PlacementAllocatesDesignators()
        {
            var sheet = new SchematicSheet();

            SchematicComponent r1 = sheet.AddComponent("resistor", 0, 0);
            SelfTestHost.Check(r1 != null && r1.Id == "R1",
                "the first resistor is R1");
            SelfTestHost.CheckEqual("1k", r1.Value,
                "a fresh resistor carries the catalog default value");

            SchematicComponent r2 = sheet.AddComponent("resistor", 6, 0);
            SelfTestHost.CheckEqual("R2", r2.Id, "the second resistor is R2");

            SchematicComponent c1 = sheet.AddComponent("cap", 12, 0);
            SelfTestHost.CheckEqual("C1", c1.Id,
                "the first capacitor is C1 (prefix families do not share counters)");

            SchematicComponent g1 = sheet.AddComponent("gnd", 12, 4);
            SelfTestHost.CheckEqual("GND1", g1.Id,
                "the ground instance gets a unique id");
            SelfTestHost.CheckEqual("GND", g1.Designator,
                "but a human reads it as GND");

            SelfTestHost.Check(sheet.AddComponent("no-such-part", 0, 0) == null,
                "an unknown part id places nothing");

            // Deleting R1 takes its wires with it — no dangling endpoints.
            SchematicWire wire = sheet.AddWire(
                WireEndpoint.OnPin(r1.Id, "1"),
                WireEndpoint.OnPin(r2.Id, "1"));
            SelfTestHost.Check(wire != null, "the wire was created");
            SelfTestHost.CheckEqual(1, sheet.Wires.Count, "the sheet holds one wire");
            sheet.RemoveComponent(r1.Id);
            SelfTestHost.CheckEqual(0, sheet.Wires.Count,
                "deleting R1 removed the wire attached to it");
            SelfTestHost.Check(sheet.FindComponent(r1.Id) == null,
                "R1 is gone from the sheet");

            // Counters never reuse: after R1 is deleted, R2 still exists and
            // the next resistor is R3.
            SchematicComponent r3 = sheet.AddComponent("resistor", 0, 6);
            SelfTestHost.CheckEqual("R3", r3.Id,
                "a deleted designator is never reissued");
        }

        // -------------------------------------------------------------- 3

        private static void RotationAndMirrorTransformPins()
        {
            var sheet = new SchematicSheet();
            SchematicComponent r = sheet.AddComponent("resistor", 5, 4);

            double wx, wy;
            LibraryPart part = PowerLabLibrary.Find("resistor");
            r.TryPinWorld(part, "1", out wx, out wy);
            SelfTestHost.Check(wx == 2.0 && wy == 4.0,
                "at rotation 0 pin 1 is three cells left of the origin");

            sheet.RotateComponent(r.Id);
            r.TryPinWorld(part, "1", out wx, out wy);
            SelfTestHost.Check(wx == 5.0 && wy == 1.0,
                "after a 90-degree clockwise turn pin 1 sits above the origin");

            sheet.MirrorComponent(r.Id);
            r.TryPinWorld(part, "1", out wx, out wy);
            SelfTestHost.Check(wx == 5.0 && wy == 7.0,
                "mirroring after the turn puts pin 1 below the origin "
                + "(mirror applies before rotation)");

            SelfTestHost.CheckEqual(270, PowerLabGeometry.NormalizeRotation(-90),
                "negative angles normalise into 0..270");
            SelfTestHost.CheckEqual(90, PowerLabGeometry.NormalizeRotation(450),
                "angles wrap at 360");
            SelfTestHost.CheckEqual(0, PowerLabGeometry.NormalizeRotation(360),
                "360 is 0");
            SelfTestHost.CheckEqual(new GridPoint(3, -2),
                PowerLabGeometry.Snap(2.6, -1.6),
                "snapping rounds to the nearest cell");
        }

        // -------------------------------------------------------------- 4

        private static void RcDividerNetlistsWithGroundAsNodeZero()
        {
            SchematicSheet sheet = BuildRcDivider();
            AnalysisProfile profile = AnalysisProfile.CreateDefault();
            NetlistResult result = NetlistBuilder.Build(sheet, profile, "RC divider");

            SelfTestHost.CheckEqual(3, result.Nodes.Count,
                "the divider computes three nets (vin, mid, ground)");

            SelfTestHost.CheckEqual("0", result.NodeByPin["V1.neg"],
                "the source return is node 0");
            SelfTestHost.CheckEqual("0", result.NodeByPin["C1.2"],
                "the capacitor return shares node 0");
            SelfTestHost.CheckEqual("0", result.NodeByPin["GND1.g"],
                "the ground symbol IS node 0");

            SelfTestHost.Check(result.NodeByPin["V1.pos"] == result.NodeByPin["R1.1"]
                && result.NodeByPin["V1.pos"] != "0",
                "the source output and the resistor's first pin share the supply net");
            SelfTestHost.Check(result.NodeByPin["R1.2"] == result.NodeByPin["C1.1"]
                && result.NodeByPin["R1.2"] != "0",
                "the resistor and the capacitor meet on the mid net");
            SelfTestHost.Check(result.NodeByPin["V1.pos"] != result.NodeByPin["R1.2"],
                "the supply net and the mid net are different nets");

            string rLine = FindLine(result.ElementLines, "R1 ");
            string vLine = FindLine(result.ElementLines, "V1 ");
            string cLine = FindLine(result.ElementLines, "C1 ");
            SelfTestHost.Check(rLine != null && rLine.EndsWith(" 1k", StringComparison.Ordinal),
                "R1 is netlisted with its 1k value");
            SelfTestHost.Check(vLine != null && vLine.Contains("DC 12"),
                "V1 is netlisted as a 12 V DC source");
            SelfTestHost.Check(cLine != null && cLine.EndsWith(" 100n", StringComparison.Ordinal),
                "C1 is netlisted with its 100n value");

            SelfTestHost.CheckEqual(".tran 0.000001 0.01", result.Directive,
                "the default profile emits the documented transient directive");

            SelfTestHost.CheckEqual(0, result.Warnings.Count,
                "a complete, grounded, fully-supported sheet produces no warnings "
                + "(warnings: " + string.Join(" | ", result.Warnings.ToArray()) + ")");

            string text = result.ComposeText();
            SelfTestHost.Check(text.StartsWith("* RC divider", StringComparison.Ordinal),
                "the deck opens with its title line");
            SelfTestHost.Check(text.EndsWith(".end", StringComparison.Ordinal),
                "the deck closes with .end");
        }

        // -------------------------------------------------------------- 5

        private static void NetLabelsNameFloatingNetsHonestly()
        {
            var sheet = new SchematicSheet();
            SchematicComponent r = sheet.AddComponent("resistor", 0, 0);
            sheet.AddWire(
                WireEndpoint.OnPin(r.Id, "1"),
                WireEndpoint.OnCell(5, 0));
            sheet.AddLabel("VIN", 4, 0);

            NetlistResult result = NetlistBuilder.Build(sheet, null, "labelled");
            SelfTestHost.CheckEqual("VIN", result.NodeByPin["R1.1"],
                "a label on the wire names the net");
            SelfTestHost.CheckEqual(2, result.Nodes.Count,
                "the labelled half is one net and the unwired pin another");
            SelfTestHost.Check(result.NodeByPin["R1.2"].StartsWith("n",
                StringComparison.Ordinal),
                "the unnamed floating net gets an automatic n-number");
            bool floatingWarned = false;
            for (int i = 0; i < result.Warnings.Count; i++)
            {
                if (result.Warnings[i].Contains("R1.2 is floating")) floatingWarned = true;
            }
            SelfTestHost.Check(floatingWarned,
                "the unwired second pin is reported as floating, not hidden");
            bool profileWarned = false;
            for (int i = 0; i < result.Warnings.Count; i++)
            {
                if (result.Warnings[i].Contains("no analysis profile")) profileWarned = true;
            }
            SelfTestHost.Check(profileWarned,
                "a build without a profile says so instead of silently omitting .end data");

            SelfTestHost.CheckEqual("out_", PowerLabGeometry.SanitizeNetName("out+"),
                "label text is made SPICE-safe");
            SelfTestHost.CheckEqual("n_3v3", PowerLabGeometry.SanitizeNetName("3v3"),
                "a name never starts with a digit");
        }

        // -------------------------------------------------------------- 6

        private static void UnsupportedPartsWarnInsteadOfSilence()
        {
            var sheet = new SchematicSheet();
            SchematicComponent t = sheet.AddComponent("transformer", 0, 0);
            SchematicComponent u = sheet.AddComponent("opamp", 10, 0);
            SchematicComponent s = sheet.AddComponent("switch", 20, 0);

            NetlistResult result = NetlistBuilder.Build(sheet, null, "unsupported");

            bool transformerWarned = false, opampWarned = false, switchWarned = false,
                skipLine = false;
            for (int i = 0; i < result.Warnings.Count; i++)
            {
                string w = result.Warnings[i];
                if (w.Contains(t.Id) && w.Contains("transformer")) transformerWarned = true;
                if (w.Contains(u.Id) && w.Contains("OPAMP_IDEAL")) opampWarned = true;
                if (w.Contains(s.Id) && w.Contains("closed resistor")) switchWarned = true;
            }
            for (int i = 0; i < result.ElementLines.Count; i++)
            {
                if (result.ElementLines[i].StartsWith("* skipped " + t.Id,
                    StringComparison.Ordinal)) skipLine = true;
            }

            SelfTestHost.Check(transformerWarned,
                "the transformer's missing model surfaces as a warning");
            SelfTestHost.Check(skipLine,
                "and as a comment line in the deck itself");
            SelfTestHost.Check(opampWarned,
                "the op-amp's placeholder model is called out by name");
            SelfTestHost.Check(switchWarned,
                "the switch admits it is a closed resistor for now");
        }

        // -------------------------------------------------------------- 7

        private static void DocumentRoundTripsAsJson()
        {
            PowerLabDocument doc = PowerLabDocument.CreateNew("PSU demo");
            SchematicComponent r1 = doc.Sheet.AddComponent("resistor", 0, 0);
            doc.Sheet.AddComponent("resistor", 6, 0);
            doc.Sheet.AddComponent("gnd", 0, 6);
            doc.Sheet.AddWire(
                WireEndpoint.OnPin(r1.Id, "1"),
                WireEndpoint.OnCell(-6, 0));
            doc.Sheet.AddLabel("VIN", -3, 0);

            string json = doc.ToJson();
            PowerLabLoadResult loaded = PowerLabDocument.LoadFromJson(json);
            SelfTestHost.Check(loaded != null && loaded.Ok,
                "the document round-trips through JSON ("
                + (loaded == null ? "null" : loaded.Outcome.ToString()) + ")");
            if (loaded != null && loaded.Ok)
            {
                PowerLabDocument back = loaded.Document;
                SelfTestHost.CheckEqual("PSU demo", back.Title, "the title survives");
                SelfTestHost.CheckEqual(3, back.Sheet.Components.Count,
                    "three components survive");
                SelfTestHost.CheckEqual(1, back.Sheet.Wires.Count, "the wire survives");
                SelfTestHost.CheckEqual(1, back.Sheet.Labels.Count, "the label survives");
                SelfTestHost.CheckEqual("VIN", back.Sheet.Labels[0].Text,
                    "the label text survives");

                // Designator counters are DERIVED, so they resume correctly.
                SchematicComponent r3 = back.Sheet.AddComponent("resistor", 12, 0);
                SelfTestHost.CheckEqual("R3", r3.Id,
                    "after reload the next resistor is R3, not R1");
            }

            PowerLabLoadResult notJson = PowerLabDocument.LoadFromJson("hello");
            SelfTestHost.Check(notJson.Outcome == PowerLabLoadOutcome.NotADocument,
                "plain text is refused as NotADocument");

            PowerLabLoadResult foreign = PowerLabDocument.LoadFromJson(
                "{\"SomethingElse\": 1}");
            SelfTestHost.Check(foreign.Outcome == PowerLabLoadOutcome.NotADocument,
                "foreign JSON is refused, not half-loaded");

            PowerLabLoadResult newer = PowerLabDocument.LoadFromJson(
                "{\"Product\":\"power-lab\",\"SchemaVersion\":99}");
            SelfTestHost.Check(newer.Outcome == PowerLabLoadOutcome.NewerThanCode,
                "a newer schema refuses the WHOLE file (handbook D3)");

            // A wire pointing at a component that is not in the document is
            // InvalidContent — the structural sanity gate.
            string broken = json.Replace("\"ComponentId\": \"R1\"",
                "\"ComponentId\": \"R9\"");
            PowerLabLoadResult dangling = PowerLabDocument.LoadFromJson(broken);
            SelfTestHost.Check(dangling.Outcome == PowerLabLoadOutcome.InvalidContent,
                "a wire referencing a missing component is InvalidContent ("
                + dangling.Outcome + ")");
        }

        // -------------------------------------------------------------- 8

        private static void AnalysisDirectivesAreExact()
        {
            AnalysisProfile p = AnalysisProfile.CreateDefault();
            SelfTestHost.CheckEqual(".tran 0.000001 0.01", p.ToSpiceDirective(),
                "default transient directive");

            p.Kind = PowerLabAnalysisKind.OperatingPoint;
            SelfTestHost.CheckEqual(".op", p.ToSpiceDirective(), "operating point");

            p.Kind = PowerLabAnalysisKind.AcSweep;
            SelfTestHost.CheckEqual(".ac dec 10 1 1000000", p.ToSpiceDirective(),
                "default AC sweep");

            p.Kind = PowerLabAnalysisKind.DcSweep;
            p.DcSourceRef = "V1";
            SelfTestHost.CheckEqual(".dc V1 0 10 0.1", p.ToSpiceDirective(),
                "DC sweep with the documented defaults");

            p.TranStart = 1.0;
            p.TranStop = 0.5;
            p.Kind = PowerLabAnalysisKind.Transient;
            List<string> errors = p.Validate();
            SelfTestHost.Check(errors.Count > 0,
                "a transient window that runs backwards is refused with messages");

            p = AnalysisProfile.CreateDefault();
            p.TranStep = p.TranStop - p.TranStart + 1;
            SelfTestHost.Check(p.Validate().Count > 0,
                "a step larger than the window is refused");

            p = AnalysisProfile.CreateDefault();
            p.AcStopHz = p.AcStartHz;
            p.Kind = PowerLabAnalysisKind.AcSweep;
            SelfTestHost.Check(p.Validate().Count > 0,
                "an AC sweep whose stop equals its start is refused");

            p = AnalysisProfile.CreateDefault();
            p.Kind = PowerLabAnalysisKind.DcSweep;
            p.DcSourceRef = "";
            SelfTestHost.Check(p.Validate().Count > 0,
                "a DC sweep without a source is refused");
        }

        // -------------------------------------------------------------- helpers

        private static SchematicSheet BuildRcDivider()
        {
            var sheet = new SchematicSheet();
            SchematicComponent v = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r = sheet.AddComponent("resistor", 6, 0);
            SchematicComponent c = sheet.AddComponent("cap", 12, 0);
            SchematicComponent g = sheet.AddComponent("gnd", 12, 4);
            sheet.AddWire(WireEndpoint.OnPin(v.Id, "pos"), WireEndpoint.OnPin(r.Id, "1"));
            sheet.AddWire(WireEndpoint.OnPin(r.Id, "2"), WireEndpoint.OnPin(c.Id, "1"));
            sheet.AddWire(WireEndpoint.OnPin(c.Id, "2"), WireEndpoint.OnPin(g.Id, "g"));
            sheet.AddWire(WireEndpoint.OnPin(v.Id, "neg"), WireEndpoint.OnPin(g.Id, "g"));
            return sheet;
        }

        private static string FindLine(List<string> lines, string prefix)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].StartsWith(prefix, StringComparison.Ordinal))
                    return lines[i];
            }
            return null;
        }
    }
}
