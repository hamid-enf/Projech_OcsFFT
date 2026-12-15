using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum JumperRole { Signal, Ground, PositiveSupply }

    /// <summary>A physical jumper between holes, independent of any component.
    /// Role/colour never assign voltage or merge ideal nets.</summary>
    public sealed class BreadboardJumper
    {
        public string Id { get; private set; }
        public BreadboardContactLocation Start { get; private set; }
        public BreadboardContactLocation End { get; private set; }
        public JumperRole Role { get; private set; }
        public string ColorHex { get; private set; }
        public ParameterSpec Resistance { get; private set; }
        public JumperConductorModel Conductor { get; }
        public bool ExactPolyline { get; }
        public bool HasAuthoredPath => ExactPolyline || _bends.Count > 0;
        private readonly List<WireRoutePoint> _bends;
        /// <summary>Intermediate anchors in the start board's local frame.</summary>
        public IReadOnlyList<WireRoutePoint> Bends { get { return _bends.AsReadOnly(); } }

        public BreadboardJumper(string id, BreadboardContactLocation start,
            BreadboardContactLocation end, JumperRole role, string colorHex,
            ParameterSpec resistance, IEnumerable<WireRoutePoint> bends = null,JumperConductorModel conductor=null, bool exactPolyline=false)
        {
            // Reuse the stable identifier alphabet used by synthetic elements.
            new ComponentInstanceId(id);
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("jumper id is required");
            if (start.BoardId.IsEmpty || end.BoardId.IsEmpty || start.Equals(end))
                throw new ArgumentException("a jumper requires two distinct physical holes");
            if (!Enum.IsDefined(typeof(JumperRole), role)) throw new ArgumentOutOfRangeException(nameof(role));
            colorHex = NormalizeColor(colorHex);
            if (resistance == null || resistance.Unit != "ohm" || resistance.Min < 0
                || double.IsNaN(resistance.Typ) || double.IsInfinity(resistance.Typ)
                || double.IsNaN(resistance.Max) || double.IsInfinity(resistance.Max)
                || double.IsNaN(resistance.Min) || double.IsInfinity(resistance.Min))
                throw new ArgumentException("jumper resistance must be finite, non-negative and in ohms");
            _bends = new List<WireRoutePoint>();
            if(bends!=null)
                foreach(var point in bends)
                {
                    if(_bends.Count==256) throw new ArgumentException("a jumper may have at most 256 bends");
                    if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z) ||
                        Math.Abs(point.X) > 10 || Math.Abs(point.Y) > 10 || Math.Abs(point.Z) > 10)
                        throw new ArgumentException("Jumper coordinates must be finite within the local 10 m envelope.");
                    _bends.Add(point);
                }
            ExactPolyline = exactPolyline;
            Conductor=conductor;
            Id = id; Start = start; End = end; Role = role;
            ColorHex = colorHex.ToUpperInvariant(); Resistance = resistance;
        }

        public BreadboardJumper Clone()
        {
            var conductor=Conductor==null?null:new JumperConductorModel(Conductor.Material,
                Conductor.Length.Clone(),Conductor.Diameter.Clone(),Conductor.Resistivity25.Clone(),
                Conductor.TemperatureCoefficient.Clone(),Conductor.Inductance.Clone());
            return new BreadboardJumper(Id,Start,End,Role,ColorHex,Resistance.Clone(),_bends,conductor,ExactPolyline);
        }
        public static string NormalizeColor(string colorHex)
        {
            if (colorHex == null || colorHex.Length != 7 || colorHex[0] != '#')
                throw new ArgumentException("jumper colour must be #RRGGBB");
            for (int i = 1; i < 7; i++)
                if (!Uri.IsHexDigit(colorHex[i])) throw new ArgumentException("invalid jumper colour");
            return colorHex.ToUpperInvariant();
        }

        public static BreadboardJumper Estimated(string id, BreadboardContactLocation start,
            BreadboardContactLocation end, JumperRole role, string color)
        {
            return new BreadboardJumper(id, start, end, role, color,
                ParameterSpec.Symmetric("Rjumper", "ohm", 0.02, 100,
                    new Provenance(SourceKind.Estimated, "generic jumper estimate; replace with measurement",
                        "DC/low-frequency resistive model only; no wire L/C", 100)));
        }
    }
}
