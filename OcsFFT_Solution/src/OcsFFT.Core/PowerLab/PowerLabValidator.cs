// =====================================================================
// PowerLabValidator — the Validate button's engine (round-11).
//
// The owner's ask: one more transport button next to Play — Validate —
// whose job is checking the DRAWN CONNECTIONS: are the nets joined
// exactly at the nodes where they must be, are there open nodes, and
// whatever else the plan needs before a run. If the plan is sound the
// log says PLAN SUCCESSFUL; if not, every bug is listed there so he can
// fix it and validate again. The report lands in the right dock's
// Validate tab.
//
// What it checks, in order:
//   1. CONNECTIVITY — the netlist's own honesty (floating pins, the
//      missing-ground law, labels off-wire, values, overload cuts).
//      Floating pins and a missing ground are ERRORS: the connections
//      are not where they must be. Style/model notes stay warnings.
//   2. OPEN NODES — a net made only of wires (no component pin ever
//      touches it) is a wire loop to nowhere: an error. A free wire
//      end that touches nothing at all (no pin, no other wire) is
//      reported as an open node warning — it is legal to leave an end
//      hanging, but a validation pass should say so out loud.
//   3. ENGINE DRY-RUN — build the simulation engine and take one tiny
//      step: the deck cross-check, the model coverage warnings and a
//      solvable matrix, all proven before the user presses Play.
//
// The result is a text report: [ERROR]/[WARN]/[OK] lines, a summary,
// and the PLAN SUCCESSFUL banner when nothing failed.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.PowerLab
{
    public sealed class PowerLabValidationResult
    {
        public List<string> Errors { get; private set; }
        public List<string> Warnings { get; private set; }
        public List<string> Info { get; private set; }

        public bool Passed
        {
            get { return Errors.Count == 0; }
        }

        public PowerLabValidationResult()
        {
            Errors = new List<string>();
            Warnings = new List<string>();
            Info = new List<string>();
        }

        /// <summary>The log text for the Validate tab — deterministic,
        /// so the self-test can pin the banner.</summary>
        public string ComposeText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Power Lab — connection validation");
            sb.AppendLine();
            for (int i = 0; i < Errors.Count; i++)
                sb.AppendLine("[ERROR] " + Errors[i]);
            for (int i = 0; i < Warnings.Count; i++)
                sb.AppendLine("[WARN]  " + Warnings[i]);
            for (int i = 0; i < Info.Count; i++)
                sb.AppendLine("[OK]    " + Info[i]);
            sb.AppendLine();
            if (Passed)
            {
                sb.Append("PLAN SUCCESSFUL — every connection is where it should be (")
                    .Append(Warnings.Count.ToString(CultureInfo.InvariantCulture))
                    .Append(" warning(s)).");
            }
            else
            {
                sb.Append("VALIDATION FAILED — ")
                    .Append(Errors.Count.ToString(CultureInfo.InvariantCulture))
                    .Append(" error(s), ")
                    .Append(Warnings.Count.ToString(CultureInfo.InvariantCulture))
                    .Append(" warning(s). Fix the errors and validate again.");
            }
            return sb.ToString();
        }
    }

    public static class PowerLabValidator
    {
        public static PowerLabValidationResult Validate(SchematicSheet sheet,
            AmbientConditions ambient)
        {
            var result = new PowerLabValidationResult();
            if (sheet == null)
            {
                result.Errors.Add("no sheet to validate");
                return result;
            }

            // -- 1. connectivity: the netlist's honesty, classified.
            NetlistResult nets;
            try
            {
                nets = NetlistBuilder.Build(sheet, null, "validate");
            }
            catch (Exception ex)
            {
                result.Errors.Add("the netlist could not be built: " + ex.Message);
                return result;
            }
            for (int i = 0; i < nets.Warnings.Count; i++)
            {
                string w = nets.Warnings[i];
                if (w.IndexOf("no analysis profile", StringComparison.Ordinal) >= 0)
                    continue;   // validation runs without a profile by design
                if (w.IndexOf("is floating", StringComparison.Ordinal) >= 0
                    || w.IndexOf("no ground symbol", StringComparison.Ordinal) >= 0
                    || w.IndexOf("open circuit", StringComparison.Ordinal) >= 0
                    || w.IndexOf("no value set", StringComparison.Ordinal) >= 0
                    || w.IndexOf("the sheet is empty", StringComparison.Ordinal) >= 0)
                    result.Errors.Add(w);
                else
                    result.Warnings.Add(w);
            }

            // -- 2a. open nodes: a group of wires that talks only to
            //    itself — no component pin and no net label ever lands
            //    on it (the netlist tables only pin/label nets, so
            //    this is found on the geometry, junction law included).
            FindWireOnlyNets(sheet, result);

            // -- 2c. a short: both pins of a two-pin part sharing one
            //    net (a wire drawn across the part). Legal to draw —
            //    the engine obeys the physics — but say it out loud.
            for (int i = 0; i < sheet.Components.Count; i++)
            {
                SchematicComponent comp = sheet.Components[i];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null || part.Pins == null || part.Pins.Length != 2)
                    continue;
                string first, second;
                if (nets.NodeByPin.TryGetValue(
                        comp.Id + "." + part.Pins[0].Id, out first)
                    && nets.NodeByPin.TryGetValue(
                        comp.Id + "." + part.Pins[1].Id, out second)
                    && first == second)
                {
                    result.Warnings.Add(comp.Id
                        + " is shorted — both pins share net '" + first + "'");
                }
            }

            // -- 2b. dangling free ends: an end touching nothing.
            for (int w = 0; w < sheet.Wires.Count; w++)
            {
                SchematicWire wire = sheet.Wires[w];
                if (wire.Broken || wire.Points == null) continue;
                CheckFreeEnd(sheet, wire, wire.Start, result);
                CheckFreeEnd(sheet, wire, wire.End, result);
            }

            // -- 3. engine dry-run: the deck cross-check, the model
            //    coverage and a solvable matrix, proven before Play.
            try
            {
                PowerLabSimulationEngine engine =
                    PowerLabSimulationEngine.Create(sheet, ambient, nets);
                engine.Reset();
                engine.Step(1e-6);
                if (engine.Faulted)
                    result.Errors.Add("engine dry-run: " + engine.FailureDetail);
                for (int i = 0; i < engine.Warnings.Count; i++)
                    ClassifyEngineWarning(engine.Warnings[i], result);
            }
            catch (Exception ex)
            {
                result.Errors.Add("engine dry-run failed: " + ex.Message);
            }

            // -- summary info.
            result.Info.Add(sheet.Components.Count.ToString(CultureInfo.InvariantCulture)
                + " parts, "
                + sheet.Wires.Count.ToString(CultureInfo.InvariantCulture)
                + " wires, "
                + nets.Nodes.Count.ToString(CultureInfo.InvariantCulture)
                + " nets checked");
            return result;
        }

        private static void ClassifyEngineWarning(string w,
            PowerLabValidationResult result)
        {
            if (w.IndexOf("no engine element", StringComparison.Ordinal) >= 0
                || w.IndexOf("differs from the deck", StringComparison.Ordinal) >= 0
                || w.IndexOf("same cell", StringComparison.Ordinal) >= 0
                || w.IndexOf("bad ", StringComparison.Ordinal) >= 0)
                result.Errors.Add(w);
            else
                result.Warnings.Add(w);
        }

        /// <summary>A free end that touches no pin, no other wire and
        /// no other end is an open node — legal, but said out loud.</summary>
        private static void CheckFreeEnd(SchematicSheet sheet,
            SchematicWire wire, WireEndpoint end,
            PowerLabValidationResult result)
        {
            if (end == null || end.Attached) return;
            double wx, wy;
            if (!sheet.TryResolveEndpoint(end, out wx, out wy)) return;
            GridPoint cell = PowerLabGeometry.Snap(wx, wy);

            // A pin sitting on the cell?
            for (int c = 0; c < sheet.Components.Count; c++)
            {
                SchematicComponent comp = sheet.Components[c];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null || part.Pins == null) continue;
                for (int p = 0; p < part.Pins.Length; p++)
                {
                    double px, py;
                    if (!comp.TryPinWorld(part, part.Pins[p].Id,
                            out px, out py)) continue;
                    GridPoint pin = PowerLabGeometry.Snap(px, py);
                    if (pin.X == cell.X && pin.Y == cell.Y) return;
                }
            }
            // Any other wire passing through or ending on the cell?
            for (int o = 0; o < sheet.Wires.Count; o++)
            {
                SchematicWire other = sheet.Wires[o];
                if (other == wire || other.Broken
                    || other.Points == null) continue;
                for (int s = 0; s + 1 < other.Points.Count; s++)
                {
                    if (PowerLabGeometry.PointOnSegment(cell.X, cell.Y,
                        other.Points[s].X, other.Points[s].Y,
                        other.Points[s + 1].X, other.Points[s + 1].Y,
                        1e-9))
                        return;
                }
                double ox, oy;
                if (other.Start != null
                    && sheet.TryResolveEndpoint(other.Start, out ox, out oy))
                {
                    GridPoint oc = PowerLabGeometry.Snap(ox, oy);
                    if (oc.X == cell.X && oc.Y == cell.Y) return;
                }
                if (other.End != null
                    && sheet.TryResolveEndpoint(other.End, out ox, out oy))
                {
                    GridPoint oc = PowerLabGeometry.Snap(ox, oy);
                    if (oc.X == cell.X && oc.Y == cell.Y) return;
                }
            }
            result.Warnings.Add("open node: wire " + wire.Id
                + "'s free end at ("
                + cell.X.ToString(CultureInfo.InvariantCulture) + ", "
                + cell.Y.ToString(CultureInfo.InvariantCulture)
                + ") connects to nothing");
        }

        /// <summary>Wire groups that talk only to themselves: no
        /// component pin and no net label ever lands on them. The
        /// netlist tables only pin/label nets, so an open loop of
        /// wire is found here, on the geometry — with the same
        /// junction law the netlist applies (shared endpoint cells,
        /// pins and ends landing on a body; never a bare crossing).</summary>
        private static void FindWireOnlyNets(SchematicSheet sheet,
            PowerLabValidationResult result)
        {
            var live = new List<SchematicWire>();
            for (int i = 0; i < sheet.Wires.Count; i++)
            {
                SchematicWire wire = sheet.Wires[i];
                if (!wire.Broken && wire.Points != null && wire.Points.Count >= 2)
                    live.Add(wire);
            }
            if (live.Count == 0) return;

            var parent = new int[live.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            for (int i = 0; i < live.Count; i++)
            {
                for (int j = i + 1; j < live.Count; j++)
                {
                    if (!WiresMeet(sheet, live[i], live[j])) continue;
                    int ri = WireFind(parent, i);
                    int rj = WireFind(parent, j);
                    if (ri != rj) parent[rj] = ri;
                }
            }

            var rootHasPin = new Dictionary<int, bool>();
            var rootHasLabel = new Dictionary<int, bool>();
            var rootWires = new Dictionary<int, List<string>>();
            for (int i = 0; i < live.Count; i++)
            {
                int root = WireFind(parent, i);
                List<string> ids;
                if (!rootWires.TryGetValue(root, out ids))
                {
                    ids = new List<string>();
                    rootWires[root] = ids;
                    rootHasPin[root] = false;
                    rootHasLabel[root] = false;
                }
                ids.Add(live[i].Id);
            }
            for (int c = 0; c < sheet.Components.Count; c++)
            {
                SchematicComponent comp = sheet.Components[c];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null || part.Pins == null) continue;
                for (int p = 0; p < part.Pins.Length; p++)
                {
                    double px, py;
                    if (!comp.TryPinWorld(part, part.Pins[p].Id, out px, out py))
                        continue;
                    GridPoint pin = PowerLabGeometry.Snap(px, py);
                    for (int i = 0; i < live.Count; i++)
                    {
                        if (!WireTouchesCell(sheet, live[i], pin)) continue;
                        rootHasPin[WireFind(parent, i)] = true;
                    }
                }
            }
            for (int l = 0; l < sheet.Labels.Count; l++)
            {
                NetLabel label = sheet.Labels[l];
                var cell = new GridPoint(label.X, label.Y);
                for (int i = 0; i < live.Count; i++)
                {
                    if (!WireTouchesCell(sheet, live[i], cell)) continue;
                    rootHasLabel[WireFind(parent, i)] = true;
                }
            }

            foreach (KeyValuePair<int, List<string>> group in rootWires)
            {
                if (rootHasPin[group.Key] || rootHasLabel[group.Key]) continue;
                result.Errors.Add("net of "
                    + group.Value.Count.ToString(CultureInfo.InvariantCulture)
                    + " wire(s) (" + group.Value[0]
                    + "…) has wires only — no component pin connects here"
                    + " (open node)");
            }
        }

        private static int WireFind(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        private static bool WiresMeet(SchematicSheet sheet,
            SchematicWire a, SchematicWire b)
        {
            double wx, wy;
            if (a.Start != null && sheet.TryResolveEndpoint(a.Start, out wx, out wy)
                && WireTouchesCell(sheet, b, PowerLabGeometry.Snap(wx, wy)))
                return true;
            if (a.End != null && sheet.TryResolveEndpoint(a.End, out wx, out wy)
                && WireTouchesCell(sheet, b, PowerLabGeometry.Snap(wx, wy)))
                return true;
            if (b.Start != null && sheet.TryResolveEndpoint(b.Start, out wx, out wy)
                && WireTouchesCell(sheet, a, PowerLabGeometry.Snap(wx, wy)))
                return true;
            if (b.End != null && sheet.TryResolveEndpoint(b.End, out wx, out wy)
                && WireTouchesCell(sheet, a, PowerLabGeometry.Snap(wx, wy)))
                return true;
            return false;
        }

        /// <summary>Does the wire pass through this cell — as an
        /// endpoint (after snapping) or across a segment?</summary>
        private static bool WireTouchesCell(SchematicSheet sheet,
            SchematicWire wire, GridPoint cell)
        {
            double wx, wy;
            if (wire.Start != null
                && sheet.TryResolveEndpoint(wire.Start, out wx, out wy))
            {
                GridPoint c = PowerLabGeometry.Snap(wx, wy);
                if (c.X == cell.X && c.Y == cell.Y) return true;
            }
            if (wire.End != null
                && sheet.TryResolveEndpoint(wire.End, out wx, out wy))
            {
                GridPoint c = PowerLabGeometry.Snap(wx, wy);
                if (c.X == cell.X && c.Y == cell.Y) return true;
            }
            for (int s = 0; s + 1 < wire.Points.Count; s++)
            {
                if (PowerLabGeometry.PointOnSegment(cell.X, cell.Y,
                    wire.Points[s].X, wire.Points[s].Y,
                    wire.Points[s + 1].X, wire.Points[s + 1].Y, 1e-9))
                    return true;
            }
            return false;
        }
    }
}
