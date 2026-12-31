// =====================================================================
// ENF OcsFFT — Core / PowerLab / PowerLabGrid.cs
// ---------------------------------------------------------------------
// The schematic sheet's coordinate law for the Power Lab instrument.
//
// A schematic is drawn on an INTEGER CELL GRID (Altium's 100-mil grid is
// the mental model): components sit on cell corners, pins live at fixed
// local offsets from their component's origin, and wires run between
// resolved pin positions or free cells. Keeping cells integral while
// symbol geometry stays in fractional local cells gives snapping for
// free without corrupting the drawn shape.
//
// Rotation is 0/90/180/270 clockwise in SCREEN coordinates (y grows
// downward — the WPF convention), applied AFTER an optional horizontal
// mirror. The transform order (mirror, then rotate) matches every EDA
// tool's behaviour: M then R is not R then M.
//
// Power Lab is a separate instrument from the Circuit Lab 3D: no scene,
// no physics seats, no breadboard — a 2D sheet only.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>An integer cell coordinate on the schematic sheet. Equality
    /// is structural: two endpoints at the same cell ARE the same junction.</summary>
    public struct GridPoint : IEquatable<GridPoint>
    {
        public int X { get; set; }
        public int Y { get; set; }

        public GridPoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public static GridPoint Origin { get { return new GridPoint(0, 0); } }

        public bool Equals(GridPoint other) { return X == other.X && Y == other.Y; }

        public override bool Equals(object obj)
        {
            return obj is GridPoint && Equals((GridPoint)obj);
        }

        public override int GetHashCode()
        {
            unchecked { return (X * 397) ^ Y; }
        }

        public static bool operator ==(GridPoint a, GridPoint b) { return a.Equals(b); }
        public static bool operator !=(GridPoint a, GridPoint b) { return !a.Equals(b); }

        public override string ToString()
        {
            return "(" + X.ToString(CultureInfo.InvariantCulture) + ","
                + Y.ToString(CultureInfo.InvariantCulture) + ")";
        }
    }

    /// <summary>The local→world transform, snapping, distances and the
    /// SPICE number format. Everything here is pure and unit-tested by
    /// PowerLabSelfTest — the window must never carry its own copy of
    /// this arithmetic (two transforms that disagree place a pin where
    /// no wire can reach it).</summary>
    public static class PowerLabGeometry
    {
        public const int RotationStepDegrees = 90;

        /// <summary>Any angle snaps to the nearest quarter turn; the sheet
        /// only ever stores 0, 90, 180 or 270.</summary>
        public static int NormalizeRotation(int degrees)
        {
            int wrapped = degrees % 360;
            if (wrapped < 0) wrapped += 360;
            int snapped = ((wrapped + (RotationStepDegrees / 2)) / RotationStepDegrees)
                * RotationStepDegrees;
            if (snapped == 360) snapped = 0;
            return snapped;
        }

        /// <summary>Local symbol coordinates → world offset from the
        /// component origin. Mirror flips X first, then the quarter-turn
        /// rotates clockwise on screen (y down).</summary>
        public static void TransformLocal(double lx, double ly,
            int rotationDegrees, bool mirrored, out double wx, out double wy)
        {
            if (mirrored) lx = -lx;
            switch (NormalizeRotation(rotationDegrees))
            {
                case 90: wx = -ly; wy = lx; break;
                case 180: wx = -lx; wy = -ly; break;
                case 270: wx = ly; wy = -lx; break;
                default: wx = lx; wy = ly; break;
            }
        }

        /// <summary>The cell a screen/mouse position snaps to (round-half-up
        /// away from zero is NOT wanted — plain midpoint rounding).</summary>
        public static GridPoint Snap(double x, double y)
        {
            return new GridPoint((int)Math.Floor(x + 0.5), (int)Math.Floor(y + 0.5));
        }

        public static double Distance(double x1, double y1, double x2, double y2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Distance from a point to the segment a→b, in the same
        /// units as the inputs (cells). Used for wire hit-testing and for
        /// placing a net label ON a wire.</summary>
        public static double DistanceToSegment(double px, double py,
            double ax, double ay, double bx, double by)
        {
            double dx = bx - ax;
            double dy = by - ay;
            double lengthSquared = dx * dx + dy * dy;
            if (lengthSquared < 1e-12)
                return Distance(px, py, ax, ay);
            double t = ((px - ax) * dx + (py - ay) * dy) / lengthSquared;
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;
            return Distance(px, py, ax + t * dx, ay + t * dy);
        }

        /// <summary>True when the point lies on the segment within tolerance
        /// (cells). Net labels attach to wires with this, never with a
        /// separate guessing pass in the window.</summary>
        public static bool PointOnSegment(double px, double py,
            double ax, double ay, double bx, double by, double tolerance)
        {
            return DistanceToSegment(px, py, ax, ay, bx, by) <= tolerance;
        }

        // -------------------------------------------------- Route45 v2
        // The router is an octile A* over the cell grid (the standard
        // behind Freerouting / Lee-maze PCB routers): eight moves,
        // diagonal cost sqrt(2), an admissible octile heuristic, and a
        // turn penalty (0.5 into a straight, 1.0 into a diagonal — the
        // asymmetry picks the classic diagonal-first SHAPE when both
        // shapes cost the same) so equal-length paths come out with the
        // fewest bends. Two laws keep it honest:
        //   * determinism — expansion order and (f, seq) tie-breaks are
        //     fixed, so the same input always yields the same copper
        //     (the proof tests compare exact vertex lists);
        //   * diagonal-FIRST on ties — the classic 45° shape the
        //     original greedy produced ((0,0)->(5,3) still bends at
        //     (3,3), etc.), so no wire silently reshapes.
        // Blocked cells (foreign component bodies) are walked AROUND,
        // not through; if the box walls the goal in, the greedy
        // straight-line fallback keeps the old behaviour instead of
        // failing.

        private const double RouteSqrt2 = 1.4142135623730951;
        private const double RouteTurnPenalty = 0.5;
        private const int RouteNodeCap = 200000;
        private const int RouteBoxMargin = 10;

        private struct RouteState : IEquatable<RouteState>
        {
            public int X;
            public int Y;
            public int Dir; // canonical (ddy+1)*3+(ddx+1), -1 = none

            public bool Equals(RouteState other)
            {
                return X == other.X && Y == other.Y && Dir == other.Dir;
            }

            public override bool Equals(object obj)
            {
                return obj is RouteState && Equals((RouteState)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = X;
                    h = (h * 397) ^ Y;
                    h = (h * 397) ^ Dir;
                    return h;
                }
            }
        }

        private struct RouteNode
        {
            public RouteState State;
            public double G;
        }

        private struct RoutePriority : IComparable<RoutePriority>
        {
            public double F;
            public long Seq;

            public int CompareTo(RoutePriority other)
            {
                int c = F.CompareTo(other.F);
                return c != 0 ? c : Seq.CompareTo(other.Seq);
            }
        }

        /// <summary>The angle-legal path between two cells: only 45° and
        /// 90° segments (octile A* — see Route45 v2 above). Both
        /// endpoints are included; a straight or pure-diagonal leg is
        /// two points, a same-cell hop is one.</summary>
        public static List<GridPoint> Route45(GridPoint from, GridPoint to)
        {
            return Route45(from, to, null);
        }

        /// <summary>Same router with obstacle cells the path must walk
        /// around (foreign component bodies; the caller punches the
        /// wire's own pins by never blocking them).</summary>
        public static List<GridPoint> Route45(GridPoint from, GridPoint to,
            ICollection<GridPoint> blocked)
        {
            var path = new List<GridPoint>();
            path.Add(from);
            if (from == to) return path;

            HashSet<GridPoint> blockSet = null;
            if (blocked != null && blocked.Count > 0)
            {
                blockSet = new HashSet<GridPoint>(blocked);
                // The endpoints are never obstacles: a wire starts on a
                // pin, even when that pin overlaps a neighbour's box.
                blockSet.Remove(from);
                blockSet.Remove(to);
            }

            List<GridPoint> found = RouteSearch(from, to, blockSet);
            if (found == null) return RouteGreedy(from, to);
            return found;
        }

        /// <summary>The classic diagonal-first greedy: at most one bend,
        /// no obstacles. Used as the guaranteed fallback when the search
        // box walls the goal in.</summary>
        private static List<GridPoint> RouteGreedy(GridPoint from, GridPoint to)
        {
            var path = new List<GridPoint>();
            path.Add(from);
            if (from == to) return path;

            int dx = to.X - from.X;
            int dy = to.Y - from.Y;
            int sx = dx > 0 ? 1 : -1;
            int sy = dy > 0 ? 1 : -1;
            int ax = dx < 0 ? -dx : dx;
            int ay = dy < 0 ? -dy : dy;
            int diagonal = ax < ay ? ax : ay;

            if (diagonal > 0)
            {
                var bend = new GridPoint(from.X + sx * diagonal,
                    from.Y + sy * diagonal);
                if (bend != to) path.Add(bend);
            }
            path.Add(to);
            return path;
        }

        private static int RouteSign(int v)
        {
            return v > 0 ? 1 : (v < 0 ? -1 : 0);
        }

        private static double RouteOctile(int x, int y, int tx, int ty)
        {
            int dx = x < tx ? tx - x : x - tx;
            int dy = y < ty ? ty - y : y - ty;
            int lo = dx < dy ? dx : dy;
            int hi = dx < dy ? dy : dx;
            return hi + (RouteSqrt2 - 1.0) * lo;
        }

        /// <summary>The A* core. Returns the compressed vertex list
        /// (direction changes only) or null when the node cap or the
        /// obstacle walls stop the search (caller falls back).</summary>
        private static List<GridPoint> RouteSearch(GridPoint from,
            GridPoint to, HashSet<GridPoint> blocked)
        {
            int minX = (from.X < to.X ? from.X : to.X) - RouteBoxMargin;
            int maxX = (from.X > to.X ? from.X : to.X) + RouteBoxMargin;
            int minY = (from.Y < to.Y ? from.Y : to.Y) - RouteBoxMargin;
            int maxY = (from.Y > to.Y ? from.Y : to.Y) + RouteBoxMargin;

            var open = new PriorityQueue<RouteNode, RoutePriority>();
            var best = new Dictionary<RouteState, double>();
            var parent = new Dictionary<RouteState, RouteState>();

            var start = new RouteState
            {
                X = from.X,
                Y = from.Y,
                Dir = -1
            };
            long seq = 0;
            best[start] = 0.0;
            open.Enqueue(new RouteNode { State = start, G = 0.0 },
                new RoutePriority
                {
                    F = RouteOctile(from.X, from.Y, to.X, to.Y),
                    Seq = seq
                });

            RouteState goal = start;
            bool found = false;
            int expanded = 0;

            while (open.Count > 0)
            {
                RouteNode node = open.Dequeue();
                double recorded;
                if (!best.TryGetValue(node.State, out recorded)
                    || node.G > recorded + 1e-12)
                {
                    continue; // stale queue entry
                }
                expanded++;
                if (expanded > RouteNodeCap) return null;

                if (node.State.X == to.X && node.State.Y == to.Y)
                {
                    goal = node.State;
                    found = true;
                    break;
                }

                // Fixed neighbour order: diagonal toward the goal first,
                // then the dominant straight — the tie-break that keeps
                // the classic diagonal-first shape.
                int x = node.State.X;
                int y = node.State.Y;
                int sx = to.X > x ? 1 : (to.X < x ? -1 : 0);
                int sy = to.Y > y ? 1 : (to.Y < y ? -1 : 0);
                int adx = to.X > x ? to.X - x : x - to.X;
                int ady = to.Y > y ? to.Y - y : y - to.Y;

                var ndx = new int[8];
                var ndy = new int[8];
                int count = 0;
                if (sx != 0 && sy != 0)
                {
                    ndx[count] = sx; ndy[count] = sy; count++;
                }
                if (adx >= ady)
                {
                    if (sx != 0) { ndx[count] = sx; ndy[count] = 0; count++; }
                    if (sy != 0) { ndx[count] = 0; ndy[count] = sy; count++; }
                }
                else
                {
                    if (sy != 0) { ndx[count] = 0; ndy[count] = sy; count++; }
                    if (sx != 0) { ndx[count] = sx; ndy[count] = 0; count++; }
                }
                for (int ox = -1; ox <= 1; ox++)
                {
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        if (ox == 0 && oy == 0) continue;
                        bool seen = false;
                        for (int k = 0; k < count; k++)
                        {
                            if (ndx[k] == ox && ndy[k] == oy)
                            {
                                seen = true;
                                break;
                            }
                        }
                        if (!seen)
                        {
                            ndx[count] = ox; ndy[count] = oy; count++;
                        }
                    }
                }

                for (int n = 0; n < count; n++)
                {
                    int ddx = ndx[n];
                    int ddy = ndy[n];
                    int nx = x + ddx;
                    int ny = y + ddy;
                    if (nx < minX || nx > maxX || ny < minY || ny > maxY)
                        continue;
                    var cell = new GridPoint(nx, ny);
                    if (cell == from || cell == to)
                    {
                        // always free (endpoints were punched above)
                    }
                    else if (blocked != null && blocked.Contains(cell))
                    {
                        continue;
                    }

                    int newDir = (ddy + 1) * 3 + (ddx + 1);
                    double step = (ddx != 0 && ddy != 0) ? RouteSqrt2 : 1.0;
                    double turn = 0.0;
                    if (node.State.Dir >= 0 && node.State.Dir != newDir)
                    {
                        // Asymmetric price: ENTERING a diagonal costs
                        // double. "Diagonal-first" and "straight-first"
                        // shapes have identical segment counts, so a
                        // uniform turn fee can never separate them —
                        // this breaks the tie the proof tests pin in
                        // favour of the classic diagonal-first route.
                        int turnDdx = newDir / 3 - 1;
                        int turnDdy = newDir % 3 - 1;
                        turn = (turnDdx != 0 && turnDdy != 0)
                            ? RouteTurnPenalty * 2.0 : RouteTurnPenalty;
                    }
                    double ng = node.G + step + turn;
                    var nextState = new RouteState
                    {
                        X = nx,
                        Y = ny,
                        Dir = newDir
                    };
                    double prev;
                    if (!best.TryGetValue(nextState, out prev)
                        || ng < prev - 1e-12)
                    {
                        best[nextState] = ng;
                        parent[nextState] = node.State;
                        seq++;
                        open.Enqueue(
                            new RouteNode { State = nextState, G = ng },
                            new RoutePriority
                            {
                                F = ng + RouteOctile(nx, ny, to.X, to.Y),
                                Seq = seq
                            });
                    }
                }
            }

            if (!found) return null;

            // Walk the parents back to the start, then keep only the
            // vertices where the direction changes (collinear merge).
            var cells = new List<GridPoint>();
            RouteState walk = goal;
            while (true)
            {
                cells.Add(new GridPoint(walk.X, walk.Y));
                RouteState up;
                if (!parent.TryGetValue(walk, out up)) break;
                walk = up;
            }
            cells.Reverse();

            var result = new List<GridPoint> { cells[0] };
            for (int i = 1; i + 1 < cells.Count; i++)
            {
                GridPoint prev = result[result.Count - 1];
                GridPoint cur = cells[i];
                GridPoint next = cells[i + 1];
                if (RouteSign(cur.X - prev.X) != RouteSign(next.X - cur.X)
                    || RouteSign(cur.Y - prev.Y) != RouteSign(next.Y - cur.Y))
                {
                    result.Add(cur);
                }
            }
            result.Add(cells[cells.Count - 1]);
            return result;
        }

        /// <summary>Flatten a chain of anchor cells (start, the user's
        /// corners, end) into one angle-legal point list: every leg is a
        /// Route45 and duplicated join points collapse. This is exactly
        /// what a wire stores in SchematicWire.Points and what the
        /// preview draws while routing.</summary>
        public static List<GridPoint> Route45Chain(IList<GridPoint> anchors)
        {
            return Route45Chain(anchors, null);
        }

        /// <summary>Chain with obstacle cells applied to every leg —
        /// the wire dodges foreign component bodies end to end.</summary>
        public static List<GridPoint> Route45Chain(IList<GridPoint> anchors,
            ICollection<GridPoint> blocked)
        {
            var flat = new List<GridPoint>();
            if (anchors == null || anchors.Count == 0) return flat;
            flat.Add(anchors[0]);
            for (int i = 1; i < anchors.Count; i++)
            {
                List<GridPoint> leg = Route45(anchors[i - 1], anchors[i],
                    blocked);
                if (leg == null)
                {
                    // Round-64.3: a goal cell SEALED inside a foreign
                    // part's padded bounds (a probe stub landing on a
                    // pin cell inside that part's body rect — every
                    // neighbour blocked) makes the obstacle search
                    // fail outright, and the null used to escape as a
                    // NullReferenceException that froze the self-test
                    // right after the SP checks (owner on 51932c8: the
                    // DREC/CH1 stubs). Fall back to the unblocked
                    // route: the wire still joins its true endpoints,
                    // exactly as a user-drawn straight wire would;
                    // body cells the path crosses do not conduct.
                    leg = Route45(anchors[i - 1], anchors[i], null);
                }
                if (leg == null)
                {
                    // Belt: never hand a null leg to the caller.
                    leg = new List<GridPoint>
                        { anchors[i - 1], anchors[i] };
                }
                for (int j = 0; j < leg.Count; j++)
                {
                    if (flat[flat.Count - 1] != leg[j]) flat.Add(leg[j]);
                }
            }
            return flat;
        }

        /// <summary>SPICE accepts plain decimal and E-notation; it does NOT
        /// accept 1.5e-6 style with a lowercase letter in every dialect, and
        /// it does not accept 0.30000000000000004 either. Fixed-point with
        /// up to 15 decimals in invariant culture covers every value a
        /// schematic stores (and is what the self-test pins).</summary>
        /// <summary>Smart engineering display (round-15): scale a
        /// raw value into the unit family so the reading always
        /// lands in the 1..1000 window — 0.0047 V shows "4.7 mV",
        /// 5000 A shows "5 kA", 12.345 V stays "12.345 V". Non-
        /// finite readings (an unwired meter mid-fault) show an
        /// em dash instead of a fake zero.</summary>
        public static string FormatEngineering(double value, string unit)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return "\u2014";
            if (unit == null) unit = "";
            if (value == 0.0) return "0 " + unit;
            double a = Math.Abs(value);
            double scaled = 0.0;
            string suffix = "";
            if (a >= 1000.0) { scaled = value / 1e3; suffix = "k"; }
            else if (a >= 1.0) { scaled = value; suffix = ""; }
            else if (a >= 1e-3) { scaled = value * 1e3; suffix = "m"; }
            else if (a >= 1e-6) { scaled = value * 1e6; suffix = "\u00b5"; }
            else if (a >= 1e-9) { scaled = value * 1e9; suffix = "n"; }
            else
            {
                // Do not turn a real sub-nano reading into a fake zero.
                // Scientific notation is unambiguous and preserves the
                // sign and magnitude for the meter display.
                return value.ToString("G3", CultureInfo.InvariantCulture)
                    + " " + unit;
            }
            string number = scaled.ToString("0.###",
                CultureInfo.InvariantCulture);
            if (suffix.Length == 0) return number + " " + unit;
            return number + " " + suffix + unit;
        }

        public static string FormatSpice(double value)
        {
            if (value == 0.0) return "0";
            string text = value.ToString("0.###############",
                CultureInfo.InvariantCulture);
            // The fixed-point form is convenient for ordinary schematic
            // values, but it must not erase a legitimate tiny parameter.
            if (text == "0" || text == "-0")
                return value.ToString("G17", CultureInfo.InvariantCulture);
            return text;
        }

        /// <summary>A net/label text made SPICE-safe: letters, digits and
        /// underscore only, never starting with a digit (node "1n" would be
        /// parsed as a number by some readers).</summary>
        public static string SanitizeNetName(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            char[] buffer = text.Trim().ToCharArray();
            for (int i = 0; i < buffer.Length; i++)
            {
                char c = buffer[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9') || c == '_';
                if (!ok) buffer[i] = '_';
            }
            string result = new string(buffer);
            if (result.Length == 0) return null;
            if (result[0] >= '0' && result[0] <= '9') result = "n_" + result;
            return result;
        }
    }
}
