using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class JumperEditValue
    {
        public static ParameterSpec Copy(ParameterSpec parameter)
        {
            if (parameter == null)
                return null;
            var copy = new ParameterSpec(parameter.Name, parameter.Unit, parameter.Min, parameter.Typ,
                parameter.Max, parameter.Provenance);
            if (parameter.Validity != null)
                copy.Validity = new ValidityRange(parameter.Validity.Quantity, parameter.Validity.Unit,
                    parameter.Validity.Min, parameter.Validity.Max);
            if (parameter.FrequencyValidity != null)
            {
                var range = parameter.FrequencyValidity;
                if (!range.Min.HasValue || !range.Max.HasValue)
                    throw new ArgumentException("Cannot snapshot an incomplete parameter frequency range.");
                copy.ValidWithinFrequency(range.Min.Value, range.Max.Value);
            }
            return copy;
        }
        public static JumperConductorModel Copy(JumperConductorModel conductor)
        {
            return conductor == null ? null : new JumperConductorModel(conductor.Material,
                Copy(conductor.Length), Copy(conductor.Diameter), Copy(conductor.Resistivity25),
                Copy(conductor.TemperatureCoefficient), Copy(conductor.Inductance));
        }
        public static BreadboardJumper Copy(BreadboardJumper wire)
        {
            if (wire == null)
                return null;
            return new BreadboardJumper(wire.Id, wire.Start, wire.End, wire.Role, wire.ColorHex,
                Copy(wire.Resistance), wire.Bends, Copy(wire.Conductor), wire.ExactPolyline);
        }
        private static bool Same(ValidityRange a, ValidityRange b)
        {
            if (a == null || b == null)
                return a == b;
            return a.Quantity == b.Quantity && a.Unit == b.Unit && a.Min == b.Min && a.Max == b.Max;
        }
        private static bool Same(Provenance a, Provenance b)
        {
            if (a == null || b == null)
                return a == b;
            return a.Source == b.Source && a.Reference == b.Reference && a.PageOrFigure == b.PageOrFigure &&
                a.Revision == b.Revision && a.UncertaintyPct == b.UncertaintyPct;
        }
        public static bool Same(ParameterSpec a, ParameterSpec b)
        {
            if (a == null || b == null)
                return a == b;
            return a.Name == b.Name && a.Unit == b.Unit && a.Min == b.Min && a.Typ == b.Typ && a.Max == b.Max &&
                Same(a.Provenance, b.Provenance) && Same(a.Validity, b.Validity) && Same(a.FrequencyValidity, b.FrequencyValidity);
        }
        public static bool Same(JumperConductorModel a, JumperConductorModel b)
        {
            if (a == null || b == null)
                return a == b;
            return a.Material == b.Material && Same(a.Length, b.Length) && Same(a.Diameter, b.Diameter) &&
                Same(a.Resistivity25, b.Resistivity25) && Same(a.TemperatureCoefficient, b.TemperatureCoefficient) && Same(a.Inductance, b.Inductance);
        }
        public static bool Same(BreadboardJumper a, BreadboardJumper b)
        {
            if (a == null || b == null)
                return a == b;
            if (a.Id != b.Id || !a.Start.Equals(b.Start) || !a.End.Equals(b.End) || a.Role != b.Role ||
                a.ExactPolyline != b.ExactPolyline || a.ColorHex != b.ColorHex || !Same(a.Resistance, b.Resistance) || !Same(a.Conductor, b.Conductor) || a.Bends.Count != b.Bends.Count)
                return false;
            for (int i = 0; i < a.Bends.Count; i++)
                if (!a.Bends[i].Equals(b.Bends[i]))
                    return false;
            return true;
        }
        public static BreadboardJumper Find(BreadboardWorkspace workspace, string id)
        {
            if (workspace == null || string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A jumper lookup requires workspace and exact stable id.");
            foreach (var wire in workspace.Jumpers)
                if (wire.Id == id)
                    return wire;
            return null;
        }
        public static BreadboardJumper WithPathMode(BreadboardJumper source, bool exactPolyline)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            return new BreadboardJumper(source.Id, source.Start, source.End, source.Role, source.ColorHex,
                Copy(source.Resistance), source.Bends, Copy(source.Conductor), exactPolyline);
        }
        public static BreadboardJumper WithBends(BreadboardJumper source, IEnumerable<WireRoutePoint> bends)
        {
            if (source == null || bends == null)
                throw new ArgumentNullException();
            return new BreadboardJumper(source.Id, source.Start, source.End, source.Role, source.ColorHex,
                Copy(source.Resistance), bends, Copy(source.Conductor), source.ExactPolyline);
        }
    }
}
