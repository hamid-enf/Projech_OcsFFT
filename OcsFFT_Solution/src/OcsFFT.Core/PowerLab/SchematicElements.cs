// =====================================================================
// ENF OcsFFT — Core / PowerLab / SchematicElements.cs
// ---------------------------------------------------------------------
// The four editable things on a Power Lab sheet: a component instance,
// a wire (a polyline with two ATTACHED endpoints), a net label, and the
// endpoint value object that says "this end is on pin X of Y" or "this
// end is a free cell".
//
// Endpoint attachment is EXPLICIT, never geometric guesswork at load
// time: a wire remembers which pin it was dropped on. Moving a component
// re-resolves its attached endpoints (SchematicSheet.RebindWires), so a
// drag cannot silently detach a wire — the same law the Circuit Lab 3D
// graph enforces, restated for a 2D sheet.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>A placed part: identity, catalog link, value, cell origin,
    /// orientation. Id is unique across the sheet ("R1", "GND2"); Designator
    /// is what a human reads (ground symbols all read "GND").</summary>
    public sealed class SchematicComponent
    {
        public string Id { get; set; }
        public string Designator { get; set; }
        public string PartId { get; set; }
        public string Value { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Rotation { get; set; }
        public bool Mirrored { get; set; }

        /// <summary>World position of one of this instance's pins, in cells.
        /// Needs the catalog part; returns false for an unknown part id.</summary>
        public bool TryPinWorld(LibraryPart part, string pinId, out double wx, out double wy)
        {
            wx = 0;
            wy = 0;
            if (part == null) return false;
            PartPin pin = part.FindPin(pinId);
            if (pin == null) return false;
            double ox, oy;
            PowerLabGeometry.TransformLocal(pin.Dx, pin.Dy, Rotation, Mirrored, out ox, out oy);
            wx = X + ox;
            wy = Y + oy;
            return true;
        }
    }

    /// <summary>One end of a wire. When <see cref="ComponentId"/> is set the
    /// end is attached to that component's <see cref="PinId"/> and X/Y are
    /// refreshed from the pin; otherwise X/Y is the free cell.</summary>
    public sealed class WireEndpoint
    {
        public string ComponentId { get; set; }
        public string PinId { get; set; }
        public int X { get; set; }
        public int Y { get; set; }

        [JsonIgnore]
        public bool Attached { get { return ComponentId != null; } }

        public static WireEndpoint OnPin(string componentId, string pinId)
        {
            return new WireEndpoint { ComponentId = componentId, PinId = pinId };
        }

        public static WireEndpoint OnCell(int x, int y)
        {
            return new WireEndpoint { X = x, Y = y };
        }
    }

    /// <summary>A wire: the full polyline (first and last points ARE the
    /// endpoints' resolved positions) plus the two attachments.</summary>
    public sealed class SchematicWire
    {
        public string Id { get; set; }
        public WireEndpoint Start { get; set; }
        public WireEndpoint End { get; set; }
        public List<GridPoint> Points { get; set; }

        /// <summary>The USER's corner anchors, in order — not the routed
        /// path. Points is always re-derived from (start, Corners, end)
        /// by Route45Chain, so a rebind can never mistake an old routed
        /// bend for a chosen corner (that confusion made drags GROW the
        /// wire: the "paint" bug). Empty for a direct pin-to-pin wire.</summary>
        public List<GridPoint> Corners { get; set; }

        public SchematicWire()
        {
            Points = new List<GridPoint>();
            Corners = new List<GridPoint>();
        }
    }

    /// <summary>A named net anchor. Every label with the same (sanitized)
    /// text is the same net — the SPICE net-name convention, drawn.</summary>
    public sealed class NetLabel
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
    }

    /// <summary>What kind of sheet drawing a SheetMarkup is. These are
    /// GRAPHICS, not circuit: they never enter the netlist and never
    /// carry a net (unlike NetLabel).</summary>
    public enum SheetMarkupKind
    {
        Line = 0,
        Rectangle = 1,
        Text = 2
    }

    /// <summary>A sheet drawing: a straight line (solid or dashed), a
    /// hollow rectangle, or a free-text note. Coordinates are cells.
    /// Line uses (X,Y)->(X2,Y2); Rectangle uses (X,Y) as one corner and
    /// (X2,Y2) as the opposite; Text anchors at (X,Y) with (X2,Y2) as
    /// its hit box (grows down-right from the anchor).</summary>
    public sealed class SheetMarkup
    {
        public string Id { get; set; }
        public SheetMarkupKind Kind { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int X2 { get; set; }
        public int Y2 { get; set; }
        public bool Dashed { get; set; }
        public string Text { get; set; }

        public SheetMarkup()
        {
            Text = string.Empty;
        }
    }
}
