// =====================================================================
// ENF OcsFFT — Core / PowerLab / SchematicSheet.cs
// ---------------------------------------------------------------------
// The editable sheet: components, wires, labels, and the operations the
// window (and the self-test) perform on them.
//
// Designator law: ids are allocated as prefix + (max existing + 1), so
// deleting R2 never renumbers R3, and a loaded document resumes past
// its highest id (RebuildCounters). Ground symbols share the readable
// designator "GND" while keeping unique ids ("GND1", "GND2").
//
// Every mutation that changes geometry re-resolves attached wire ends
// in the SAME call — there is no separate "fix up the wires" pass the
// window can forget.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>One sheet of a Power Lab document (phase 1: exactly one;
    /// multi-sheet hierarchy arrives with the Altium-parity phase).</summary>
    public sealed class SchematicSheet
    {
        public List<SchematicComponent> Components { get; set; }
        public List<SchematicWire> Wires { get; set; }
        public List<NetLabel> Labels { get; set; }

        public SchematicSheet()
        {
            Components = new List<SchematicComponent>();
            Wires = new List<SchematicWire>();
            Labels = new List<NetLabel>();
        }

        // ------------------------------------------------------ lookup

        public SchematicComponent FindComponent(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Components.Count; i++)
            {
                if (Components[i].Id == id) return Components[i];
            }
            return null;
        }

        public SchematicWire FindWire(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Wires.Count; i++)
            {
                if (Wires[i].Id == id) return Wires[i];
            }
            return null;
        }

        public LibraryPart PartOf(SchematicComponent component)
        {
            return component == null ? null : PowerLabLibrary.Find(component.PartId);
        }

        /// <summary>Resolved world position of an endpoint (attached ends
        /// follow their pin; free ends read their cell).</summary>
        public bool TryResolveEndpoint(WireEndpoint endpoint, out double wx, out double wy)
        {
            wx = 0;
            wy = 0;
            if (endpoint == null) return false;
            if (endpoint.Attached)
            {
                SchematicComponent comp = FindComponent(endpoint.ComponentId);
                if (comp == null) return false;
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null) return false;
                return comp.TryPinWorld(part, endpoint.PinId, out wx, out wy);
            }
            wx = endpoint.X;
            wy = endpoint.Y;
            return true;
        }

        /// <summary>The component+pin under a world point, within tolerance
        /// (cells). Pins win over bodies — wiring must never fight the
        /// symbol it is attached to.</summary>
        public bool TryFindPin(double wx, double wy, double tolerance,
            out SchematicComponent component, out PartPin pin)
        {
            component = null;
            pin = null;
            double best = tolerance;
            for (int i = 0; i < Components.Count; i++)
            {
                SchematicComponent comp = Components[i];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null || part.Pins == null) continue;
                for (int p = 0; p < part.Pins.Length; p++)
                {
                    double px, py;
                    if (!comp.TryPinWorld(part, part.Pins[p].Id, out px, out py)) continue;
                    double d = PowerLabGeometry.Distance(wx, wy, px, py);
                    if (d <= best)
                    {
                        best = d;
                        component = comp;
                        pin = part.Pins[p];
                    }
                }
            }
            return component != null;
        }

        /// <summary>The component whose transformed bounds contain the point
        /// (with a small margin), nearest centre first. Pins are tested by
        /// the caller before this.</summary>
        public SchematicComponent FindComponentAt(double wx, double wy, double margin)
        {
            SchematicComponent best = null;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < Components.Count; i++)
            {
                SchematicComponent comp = Components[i];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null) continue;
                double minX, minY, maxX, maxY;
                GetWorldBounds(comp, part, out minX, out minY, out maxX, out maxY);
                if (wx >= minX - margin && wx <= maxX + margin
                    && wy >= minY - margin && wy <= maxY + margin)
                {
                    double dx = wx - (minX + maxX) / 2.0;
                    double dy = wy - (minY + maxY) / 2.0;
                    double d = dx * dx + dy * dy;
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = comp;
                    }
                }
            }
            return best;
        }

        /// <summary>The wire whose polyline passes within tolerance of the
        /// point (cells). Straight segments only between stored points.</summary>
        public SchematicWire FindWireAt(double wx, double wy, double tolerance)
        {
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire wire = Wires[i];
                if (wire.Points == null || wire.Points.Count < 2) continue;
                for (int j = 0; j + 1 < wire.Points.Count; j++)
                {
                    GridPoint a = wire.Points[j];
                    GridPoint b = wire.Points[j + 1];
                    if (PowerLabGeometry.PointOnSegment(wx, wy, a.X, a.Y, b.X, b.Y, tolerance))
                        return wire;
                }
            }
            return null;
        }

        /// <summary>Transformed world bounds of a component's symbol+pin box.</summary>
        public static void GetWorldBounds(SchematicComponent comp, LibraryPart part,
            out double minX, out double minY, out double maxX, out double maxY)
        {
            double lx0, ly0, lx1, ly1;
            part.GetLocalBounds(out lx0, out ly0, out lx1, out ly1);
            double[] xs = new double[4];
            double[] ys = new double[4];
            double wx, wy;
            PowerLabGeometry.TransformLocal(lx0, ly0, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[0] = comp.X + wx; ys[0] = comp.Y + wy;
            PowerLabGeometry.TransformLocal(lx1, ly0, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[1] = comp.X + wx; ys[1] = comp.Y + wy;
            PowerLabGeometry.TransformLocal(lx0, ly1, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[2] = comp.X + wx; ys[2] = comp.Y + wy;
            PowerLabGeometry.TransformLocal(lx1, ly1, comp.Rotation, comp.Mirrored, out wx, out wy);
            xs[3] = comp.X + wx; ys[3] = comp.Y + wy;
            minX = Math.Min(Math.Min(xs[0], xs[1]), Math.Min(xs[2], xs[3]));
            maxX = Math.Max(Math.Max(xs[0], xs[1]), Math.Max(xs[2], xs[3]));
            minY = Math.Min(Math.Min(ys[0], ys[1]), Math.Min(ys[2], ys[3]));
            maxY = Math.Max(Math.Max(ys[0], ys[1]), Math.Max(ys[2], ys[3]));
        }

        // ---------------------------------------------------- mutation

        /// <summary>Place a new instance of a catalog part; returns null for
        /// an unknown part id. The instance carries the next free designator.</summary>
        public SchematicComponent AddComponent(string partId, int x, int y)
        {
            LibraryPart part = PowerLabLibrary.Find(partId);
            if (part == null) return null;
            string id = NextId(part.Designator);
            string designator = part.Designator == "GND" ? "GND" : id;
            var comp = new SchematicComponent
            {
                Id = id,
                Designator = designator,
                PartId = part.Id,
                Value = part.DefaultValue,
                X = x,
                Y = y,
                Rotation = 0,
                Mirrored = false
            };
            Components.Add(comp);
            return comp;
        }

        /// <summary>Remove a component and every wire attached to it. A
        /// component removal never leaves dangling endpoints behind.</summary>
        public bool RemoveComponent(string id)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            Components.Remove(comp);
            for (int i = Wires.Count - 1; i >= 0; i--)
            {
                SchematicWire wire = Wires[i];
                bool touched =
                    (wire.Start != null && wire.Start.ComponentId == id) ||
                    (wire.End != null && wire.End.ComponentId == id);
                if (touched) Wires.RemoveAt(i);
            }
            return true;
        }

        /// <summary>Move a component and re-resolve every attached wire end
        /// in one operation (the law from SchematicElements, executed).</summary>
        public bool MoveComponent(string id, int x, int y)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            comp.X = x;
            comp.Y = y;
            RebindWiresOf(id);
            return true;
        }

        public bool RotateComponent(string id)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            comp.Rotation = PowerLabGeometry.NormalizeRotation(
                comp.Rotation + PowerLabGeometry.RotationStepDegrees);
            RebindWiresOf(id);
            return true;
        }

        public bool MirrorComponent(string id)
        {
            SchematicComponent comp = FindComponent(id);
            if (comp == null) return false;
            comp.Mirrored = !comp.Mirrored;
            RebindWiresOf(id);
            return true;
        }

        /// <summary>Connect two endpoints. Both ends must resolve; the wire
        /// polyline is the straight segment between them (bends arrive with
        /// interactive routing — see the requirements roadmap).</summary>
        public SchematicWire AddWire(WireEndpoint start, WireEndpoint end)
        {
            return AddWire(start, end, null);
        }

        /// <summary>A wire from start to end through the user's corner
        /// cells. Every leg is routed by PowerLabGeometry.Route45, so the
        /// corners choose the SHAPE of the path while the algorithm
        /// guarantees the ANGLES — a click on an arbitrary cell can never
        /// produce a slanted segment. No corners = the direct angle-legal
        /// path (which is what the pin-to-pin click produces).</summary>
        public SchematicWire AddWire(WireEndpoint start, WireEndpoint end,
            IList<GridPoint> corners)
        {
            double sx, sy, ex, ey;
            if (!TryResolveEndpoint(start, out sx, out sy)) return null;
            if (!TryResolveEndpoint(end, out ex, out ey)) return null;

            var anchors = new List<GridPoint>();
            anchors.Add(PowerLabGeometry.Snap(sx, sy));
            if (corners != null)
            {
                for (int i = 0; i < corners.Count; i++) anchors.Add(corners[i]);
            }
            anchors.Add(PowerLabGeometry.Snap(ex, ey));

            var wire = new SchematicWire
            {
                Id = NextWireId(),
                Start = start,
                End = end
            };
            if (corners != null)
            {
                for (int i = 0; i < corners.Count; i++)
                    wire.Corners.Add(corners[i]);
            }
            List<GridPoint> path = PowerLabGeometry.Route45Chain(anchors);
            for (int i = 0; i < path.Count; i++) wire.Points.Add(path[i]);
            // Two pins on the SAME cell (abutting parts) collapse the
            // path to one point — store it twice so the document stays
            // loadable (the loader requires at least two points).
            if (wire.Points.Count < 2)
            {
                GridPoint only = wire.Points.Count == 1
                    ? wire.Points[0] : anchors[0];
                while (wire.Points.Count < 2) wire.Points.Add(only);
            }
            Wires.Add(wire);
            return wire;
        }

        public bool RemoveWire(string id)
        {
            SchematicWire wire = FindWire(id);
            if (wire == null) return false;
            Wires.Remove(wire);
            return true;
        }

        public NetLabel AddLabel(string text, int x, int y)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var label = new NetLabel
            {
                Id = "lbl" + (Labels.Count + 1),
                Text = text.Trim(),
                X = x,
                Y = y
            };
            Labels.Add(label);
            return label;
        }

        // -------------------------------------------------- id allocation

        /// <summary>Next free id for a designator prefix ("R" → "R3" when
        /// R1 and R2 exist). Counters are derived from the sheet itself, so
        /// a loaded document cannot desynchronise from a stored counter.</summary>
        public string NextId(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) prefix = "X";
            int max = 0;
            for (int i = 0; i < Components.Count; i++)
            {
                string id = Components[i].Id;
                if (id == null || !id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string tail = id.Substring(prefix.Length);
                int n;
                if (int.TryParse(tail, out n) && n > max) max = n;
            }
            return prefix + (max + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private string NextWireId()
        {
            int max = 0;
            for (int i = 0; i < Wires.Count; i++)
            {
                string id = Wires[i].Id;
                if (id == null || !id.StartsWith("w", StringComparison.Ordinal)) continue;
                int n;
                if (int.TryParse(id.Substring(1), out n) && n > max) max = n;
            }
            return "w" + (max + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Refresh attached endpoints of one component (after a
        /// move/rotate/mirror): the stored cell of an attached end follows
        /// the pin, and the polyline's first/last point follows the end.</summary>
        public void RebindWiresOf(string componentId)
        {
            for (int i = 0; i < Wires.Count; i++)
            {
                SchematicWire wire = Wires[i];
                RebindEnd(wire, wire.Start, true);
                RebindEnd(wire, wire.End, false);
            }
        }

        private void RebindEnd(SchematicWire wire, WireEndpoint end, bool isFirst)
        {
            if (end == null || !end.Attached || end.ComponentId == null) return;
            double wx, wy;
            if (!TryResolveEndpoint(end, out wx, out wy)) return;
            GridPoint cell = PowerLabGeometry.Snap(wx, wy);
            end.X = cell.X;
            end.Y = cell.Y;
            RebuildWire(wire);
        }

        /// <summary>Re-derive the whole path from the two endpoints and
        /// the user's stored CORNERS. Rebuilding instead of patching one
        /// leg is what stops a drag from growing the wire: the old
        /// leg-patch kept the previous routed bend as if the user had
        /// chosen it, so every mouse move inserted another zigzag — the
        /// "paint" bug from the owner's screenshot. Route45Chain is
        /// deterministic and translation-equivariant, so an unmoved wire
        /// rebuilds to the exact same points (this runs for every
        /// attached end on every move).</summary>
        private void RebuildWire(SchematicWire wire)
        {
            if (wire.Points == null) wire.Points = new List<GridPoint>();
            double sx, sy, ex, ey;
            if (!TryResolveEndpoint(wire.Start, out sx, out sy)) return;
            if (!TryResolveEndpoint(wire.End, out ex, out ey)) return;

            var anchors = new List<GridPoint>();
            anchors.Add(PowerLabGeometry.Snap(sx, sy));
            if (wire.Corners != null)
            {
                for (int i = 0; i < wire.Corners.Count; i++)
                    anchors.Add(wire.Corners[i]);
            }
            anchors.Add(PowerLabGeometry.Snap(ex, ey));

            List<GridPoint> path = PowerLabGeometry.Route45Chain(anchors);
            wire.Points.Clear();
            for (int i = 0; i < path.Count; i++) wire.Points.Add(path[i]);
            if (wire.Points.Count < 2)
            {
                GridPoint only = anchors[0];
                while (wire.Points.Count < 2) wire.Points.Add(only);
            }
        }
    }
}
