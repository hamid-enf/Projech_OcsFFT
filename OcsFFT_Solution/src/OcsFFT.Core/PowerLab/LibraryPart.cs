// =====================================================================
// ENF OcsFFT — Core / PowerLab / LibraryPart.cs
// ---------------------------------------------------------------------
// One catalog entry: the schematic SYMBOL (drawn primitives in local
// cell coordinates), the PINS (local offsets + electrical kind, in
// SPICE node order), and the NETLIST contract (template or an explicit
// reason why no line is emitted).
//
// The design decision that matters: a part is NOT two independently
// editable things (a drawing and a model) — it is ONE object, and the
// pin list is the single source of truth for BOTH hit-testing/wiring and
// netlist node order. KiCad's Pin Assignment editor exists because the
// two drifted apart; this type cannot let them.
//
// SpiceTemplate placeholders:
//   {ref}   the instance NUMBER behind the designator — the template
//           already carries the SPICE type letter, so "R{ref}" with id
//           R1 emits R1. Ids whose letters differ keep them (op-amp U1
//           → XU1 on the X-line, switch S1 → RS1 on the R-line), so the
//           line is always valid SPICE and always unique.
//   {n1}..{n6}  node names in Pins[] order
//   {value} the instance Value (falls back to DefaultValue)
// A null template with EmitsNothing=false means the part is recognized
// but cannot be netlisted yet — the builder records UnsupportedReason
// as a WARNING, never as silence.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>Electrical kind of a pin. Kept small on purpose: the
    /// schematic cares about passives, supplies, ground and direction;
    /// the full SPICE device physics lives in the model, not here.</summary>
    public enum PinElectricalType
    {
        Passive = 0,
        Power = 1,
        Ground = 2,
        Input = 3,
        Output = 4
    }

    /// <summary>What a symbol primitive draws. All coordinates are local
    /// cells; the renderer applies the component's mirror+rotation.</summary>
    public enum SymbolPrimitiveKind
    {
        Line = 0,
        /// <summary>Axis-aligned rectangle: X1,Y1 = top-left, X2,Y2 = bottom-right.</summary>
        Rectangle = 1,
        /// <summary>Circle: X1,Y1 = centre, X2 = radius (cells).</summary>
        Circle = 2,
        /// <summary>Open polyline: Points = x0,y0,x1,y1,...</summary>
        Polyline = 3
    }

    /// <summary>A pin: where it sits (local cells) and what it connects to.
    /// Ids are stable strings ("1", "pos", "g", "d", "in+") — wires and
    /// netlist node order reference them, never array indexes.</summary>
    public sealed class PartPin
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public double Dx { get; set; }
        public double Dy { get; set; }
        public PinElectricalType Type { get; set; }

        public PartPin() { }

        public PartPin(string id, string name, double dx, double dy, PinElectricalType type)
        {
            Id = id;
            Name = name;
            Dx = dx;
            Dy = dy;
            Type = type;
        }
    }

    /// <summary>One drawn stroke of a part's symbol.</summary>
    public sealed class SymbolPrimitive
    {
        public SymbolPrimitiveKind Kind { get; set; }
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
        public double[] Points { get; set; }

        public static SymbolPrimitive Line(double x1, double y1, double x2, double y2)
        {
            return new SymbolPrimitive
            {
                Kind = SymbolPrimitiveKind.Line,
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2
            };
        }

        public static SymbolPrimitive Rectangle(double x1, double y1, double x2, double y2)
        {
            return new SymbolPrimitive
            {
                Kind = SymbolPrimitiveKind.Rectangle,
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2
            };
        }

        public static SymbolPrimitive Circle(double cx, double cy, double radius)
        {
            return new SymbolPrimitive
            {
                Kind = SymbolPrimitiveKind.Circle,
                X1 = cx, Y1 = cy, X2 = radius, Y2 = 0.0
            };
        }

        public static SymbolPrimitive Polyline(params double[] points)
        {
            return new SymbolPrimitive
            {
                Kind = SymbolPrimitiveKind.Polyline,
                Points = points
            };
        }
    }

    /// <summary>A catalog entry of the Power Lab library.</summary>
    public sealed class LibraryPart
    {
        /// <summary>Stable machine id ("resistor", "npn", "transformer").</summary>
        public string Id { get; set; }
        /// <summary>Human name shown in the library panel.</summary>
        public string Name { get; set; }
        /// <summary>Library group: Passives / Sources / Semiconductors / Amplifiers / Power.</summary>
        public string Category { get; set; }
        /// <summary>Round-40: family inside the category — the tree's
        /// middle level («دیود → معمولی / زنر / LED»).</summary>
        public string Family { get; set; } = "";
        /// <summary>Round-40: the part number the tree descends to —
        /// the leaf the operator searches by.</summary>
        public string PartNumber { get; set; } = "";
        /// <summary>Designator prefix ("R", "C", "GND"…). Instances number as R1, R2…</summary>
        public string Designator { get; set; }
        public string Description { get; set; }
        /// <summary>Value assigned to a fresh instance (resistance, model name…).</summary>
        public string DefaultValue { get; set; }
        /// <summary>SPICE element template; null = no element line (see EmitsNothing / UnsupportedReason).</summary>
        public string SpiceTemplate { get; set; }
        /// <summary>True for net-only symbols (ground): they merge nets and emit nothing.</summary>
        public bool EmitsNothing { get; set; }
        /// <summary>Why this part cannot be netlisted yet (warning text when template is null).</summary>
        public string UnsupportedReason { get; set; }
        /// <summary>Honest note surfaced as a warning even when a line IS emitted
        /// (placeholder models, idealisations) — accuracy clause 2: never silent.</summary>
        public string ModelNote { get; set; }
        /// <summary>Pins in SPICE node order: template {n1} is Pins[0], {n2} is Pins[1]…</summary>
        public PartPin[] Pins { get; set; }
        public SymbolPrimitive[] Symbol { get; set; }

        public PartPin FindPin(string pinId)
        {
            if (Pins == null || pinId == null) return null;
            for (int i = 0; i < Pins.Length; i++)
            {
                if (Pins[i].Id == pinId) return Pins[i];
            }
            return null;
        }

        /// <summary>Local (untransformed) drawing bounds including pins, so
        /// hit-testing and the designator/value captions frame the whole part.</summary>
        public void GetLocalBounds(out double minX, out double minY,
            out double maxX, out double maxY)
        {
            // The accumulator runs over REF LOCALS, never over a closure:
            // CS1628 forbids touching an out parameter from inside an
            // anonymous method, and the helper below takes ref instead.
            double loX = double.MaxValue;
            double loY = double.MaxValue;
            double hiX = double.MinValue;
            double hiY = double.MinValue;

            if (Symbol != null)
            {
                for (int i = 0; i < Symbol.Length; i++)
                {
                    SymbolPrimitive p = Symbol[i];
                    switch (p.Kind)
                    {
                        case SymbolPrimitiveKind.Line:
                        case SymbolPrimitiveKind.Rectangle:
                            Include(ref loX, ref loY, ref hiX, ref hiY, p.X1, p.Y1);
                            Include(ref loX, ref loY, ref hiX, ref hiY, p.X2, p.Y2);
                            break;
                        case SymbolPrimitiveKind.Circle:
                            Include(ref loX, ref loY, ref hiX, ref hiY,
                                p.X1 - p.X2, p.Y1 - p.X2);
                            Include(ref loX, ref loY, ref hiX, ref hiY,
                                p.X1 + p.X2, p.Y1 + p.X2);
                            break;
                        case SymbolPrimitiveKind.Polyline:
                            if (p.Points != null)
                            {
                                for (int j = 0; j + 1 < p.Points.Length; j += 2)
                                    Include(ref loX, ref loY, ref hiX, ref hiY,
                                        p.Points[j], p.Points[j + 1]);
                            }
                            break;
                    }
                }
            }

            if (Pins != null)
            {
                for (int i = 0; i < Pins.Length; i++)
                    Include(ref loX, ref loY, ref hiX, ref hiY,
                        Pins[i].Dx, Pins[i].Dy);
            }

            if (loX > hiX)
            {
                loX = -1.0; loY = -1.0; hiX = 1.0; hiY = 1.0;
            }

            minX = loX;
            minY = loY;
            maxX = hiX;
            maxY = hiY;
        }

        private static void Include(ref double loX, ref double loY,
            ref double hiX, ref double hiY, double x, double y)
        {
            if (x < loX) loX = x;
            if (y < loY) loY = y;
            if (x > hiX) hiX = x;
            if (y > hiY) hiY = y;
        }
    }
}
