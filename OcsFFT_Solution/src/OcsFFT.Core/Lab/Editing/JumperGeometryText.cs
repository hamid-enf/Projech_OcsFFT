using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class JumperGeometryDraft
    {
        public string Id { get; }
        public BreadboardContactLocation Start { get; }
        public BreadboardContactLocation End { get; }
        public bool WorldCoordinates { get; }
        public bool ExactPolyline { get; }
        public IReadOnlyList<WireRoutePoint> Bends { get; }
        public string Basis { get; }
        public JumperGeometryDraft(string id, BreadboardContactLocation start, BreadboardContactLocation end,
            bool world, IEnumerable<WireRoutePoint> bends, string basis, bool exactPolyline = false)
        {
            new ComponentInstanceId(id);
            if (start.BoardId.IsEmpty || end.BoardId.IsEmpty || start.Equals(end) || bends == null ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Jumper draft needs distinct contact holes, explicit bend list and bounded edit basis.");
            var copy = new List<WireRoutePoint>();
            foreach (var point in bends)
            {
                if (Math.Abs(point.X) > 10 || Math.Abs(point.Y) > 10 || Math.Abs(point.Z) > 10)
                    throw new ArgumentException("Draft points must remain inside the 10 m support envelope.");
                copy.Add(point);
                if (copy.Count > 256)
                    throw new ArgumentException("Jumper draft supports at most 256 bends.");
            }
            Id = id;
            Start = start;
            End = end;
            ExactPolyline = exactPolyline;
            WorldCoordinates = world;
            Bends = copy.AsReadOnly();
            Basis = basis.Trim();
        }
        public BreadboardJumper Build(JumperEditContext context, bool validateSingle = true)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            var source = JumperEditValue.Find(context.Workspace, Id);
            if (source == null)
                throw new ArgumentException("Draft references a deleted/nonexistent jumper.");
            var bends = new List<WireRoutePoint>();
            BreadboardInstance board;
            if (!context.Workspace.TryGet(Start.BoardId, out board))
                throw new ArgumentException("Draft's start board does not exist.");
            foreach (var point in Bends)
            {
                if (WorldCoordinates)
                {
                    double x, y, z;
                    board.WorldToLocal(point.X, point.Y, point.Z, out x, out y, out z);
                    bends.Add(new WireRoutePoint(x, y, z));
                }
                else
                    bends.Add(point);
            }
            var result = new BreadboardJumper(Id, Start, End, source.Role, source.ColorHex,
                JumperEditValue.Copy(source.Resistance), bends, JumperEditValue.Copy(source.Conductor), ExactPolyline);
            if (validateSingle)
                context.ValidateCandidate(result, Id);
            return result;
        }
    }
    public static class JumperGeometryText
    {
        private static double Number(string text)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
                throw new ArgumentException("Jumper geometry requires finite invariant SI coordinates in metres.");
            return value;
        }
        private static void Need(string[] fields, int count)
        {
            if (fields.Length != count)
                throw new ArgumentException("Wrong jumper geometry field count for " + fields[0]);
        }
        private static BreadboardContactLocation Contact(string[] fields)
        {
            Need(fields, 5);
            int position;
            if (!int.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out position))
                throw new ArgumentException("Hole position is a zero-based nonnegative integer.");
            if (fields[4] != "terminal" && fields[4] != "rail")
                throw new ArgumentException("Hole kind must be terminal or rail.");
            return new BreadboardContactLocation(new BoardId(fields[1]), new NetId(fields[2]), position,
                fields[4] == "terminal" ? BreadboardContactKind.TerminalStrip : BreadboardContactKind.PowerRail);
        }
        public static JumperGeometryDraft Parse(string text)
        {
            if (text == null || text.Length > 131072)
                throw new ArgumentException("Jumper geometry text must fit 128 Ki characters.");
            string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            if (lines.Length > 280)
                throw new ArgumentException("Jumper geometry text must fit 280 lines.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var bends = new List<WireRoutePoint>();
            string id = null, basis = null;
            bool world = false, exact = false;
            BreadboardContactLocation start = default(BreadboardContactLocation), end = default(BreadboardContactLocation);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] fields = line.Split('|');
                for (int i = 0; i < fields.Length; i++)
                    fields[i] = fields[i].Trim();
                string key = fields[0];
                if (key != "bend" && !seen.Add(key))
                    throw new ArgumentException("Duplicate jumper geometry singleton: " + key);
                switch (key)
                {
                    case "id":
                        Need(fields, 2);
                        id = fields[1];
                        break;
                    case "start":
                        start = Contact(fields);
                        break;
                    case "end":
                        end = Contact(fields);
                        break;
                    case "frame":
                        Need(fields, 2);
                        if (fields[1] != "world" && fields[1] != "start-local")
                            throw new ArgumentException("Frame must be world or start-local.");
                        world = fields[1] == "world";
                        break;
                    case "path":
                        Need(fields, 2);
                        if (fields[1] != "polyline" && fields[1] != "legacy")
                            throw new ArgumentException("Path must be polyline or legacy (rounded anchors, or automatic without anchors).");
                        exact = fields[1] == "polyline";
                        break;
                    case "basis":
                        Need(fields, 2);
                        basis = fields[1];
                        break;
                    case "bend":
                        Need(fields, 4);
                        bends.Add(new WireRoutePoint(Number(fields[1]), Number(fields[2]), Number(fields[3])));
                        if (bends.Count > 256)
                            throw new ArgumentException("Too many jumper bend rows.");
                        break;
                    default:
                        throw new ArgumentException("Unknown jumper geometry row: " + key);
                }
            }
            foreach (string key in new[] { "id", "start", "end", "frame", "basis" })
                if (!seen.Contains(key))
                    throw new ArgumentException("Missing jumper geometry row: " + key);
            return new JumperGeometryDraft(id, start, end, world, bends, basis, exact);
        }
        private static string Field(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('|') || value.Contains('\r') || value.Contains('\n'))
                throw new ArgumentException("Jumper geometry field cannot be encoded losslessly.");
            return value;
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static void Contact(StringBuilder text, string key, BreadboardContactLocation location)
        {
            text.Append(key).Append('|').Append(Field(location.BoardId.Value)).Append('|').Append(Field(location.StripId.Value)).Append('|')
                .Append(location.Position.ToString(CultureInfo.InvariantCulture)).Append('|')
                .AppendLine(location.Kind == BreadboardContactKind.TerminalStrip ? "terminal" : "rail");
        }
        public static string Format(JumperGeometryDraft draft)
        {
            if (draft == null)
                throw new ArgumentNullException(nameof(draft));
            var text = new StringBuilder("# Saved jumper edit; SI metres, zero-based hole positions. No electrical parameter defaults are imported.\n");
            text.Append("id|").Append(Field(draft.Id)).AppendLine();
            Contact(text, "start", draft.Start);
            Contact(text, "end", draft.End);
            text.Append("frame|").AppendLine(draft.WorldCoordinates ? "world" : "start-local");
            text.Append("path|").AppendLine(draft.ExactPolyline ? "polyline" : "legacy");
            text.Append("basis|").Append(Field(draft.Basis)).AppendLine();
            foreach (var bend in draft.Bends)
                text.Append("bend|").Append(N(bend.X)).Append('|').Append(N(bend.Y)).Append('|').Append(N(bend.Z)).AppendLine();
            string result = text.ToString();
            Parse(result);
            return result;
        }
        public static JumperGeometryDraft FromWire(BreadboardJumper wire)
        {
            if (wire == null)
                throw new ArgumentNullException(nameof(wire));
            return new JumperGeometryDraft(wire.Id, wire.Start, wire.End, false, wire.Bends,
                "Explicit saved-jumper geometry edit; wire electrical parameters and cut length retained", wire.ExactPolyline);
        }
    }
}
