using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class JumperBendCommand
    {
        private static double Number(string text)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
                throw new ArgumentException("Bend command numbers must be finite invariant SI values.");
            return value;
        }
        private static int Index(string text)
        {
            int index;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out index) || index < 0 || index > 256)
                throw new ArgumentException("Bend command index must be an integer from 0 to 256.");
            return index;
        }
        private static void Fields(string[] fields, int count)
        {
            if (fields.Length != count)
                throw new ArgumentException("Wrong field count for bend command " + fields[0]);
        }
        private static WireRoutePoint Point(string[] fields, int start)
        {
            return new WireRoutePoint(Number(fields[start]), Number(fields[start + 1]), Number(fields[start + 2]));
        }
        public static BreadboardJumper Apply(BreadboardWorkspace workspace, BreadboardJumper draft, string command)
        {
            if (workspace == null || draft == null || string.IsNullOrWhiteSpace(command) || command.Length > 2048)
                throw new ArgumentException("A bend command requires a live workspace, draft and at most 2048 characters.");
            if (command.Contains('\n') || command.Contains('\r'))
                throw new ArgumentException("Only one explicit bend command is staged at a time.");
            var fields = command.Split('|');
            for (int i = 0; i < fields.Length; i++)
                fields[i] = fields[i].Trim();
            switch (fields[0])
            {
                case "insert":
                    Fields(fields, 5);
                    return JumperBendOperations.Insert(draft, Index(fields[1]), Point(fields, 2));
                case "replace":
                    Fields(fields, 5);
                    return JumperBendOperations.Replace(draft, Index(fields[1]), Point(fields, 2));
                case "remove":
                    Fields(fields, 2);
                    return JumperBendOperations.Remove(draft, Index(fields[1]));
                case "move":
                    Fields(fields, 3);
                    return JumperBendOperations.MoveIndex(draft, Index(fields[1]), Index(fields[2]));
                case "translate":
                    Fields(fields, 4);
                    return JumperBendOperations.Translate(draft, Point(fields, 1));
                case "height":
                    Fields(fields, 2);
                    return JumperBendOperations.SetHeight(draft, Number(fields[1]));
                case "rotate":
                    Fields(fields, 5);
                    return JumperBendOperations.Rotate(draft, Point(fields, 1), Number(fields[4]));
                case "mirror-x":
                case "mirror-y":
                    Fields(fields, 2);
                    return JumperBendOperations.Mirror(draft, Number(fields[1]), fields[0] == "mirror-x");
                case "reverse":
                    Fields(fields, 1);
                    return JumperBendOperations.Reverse(workspace, draft);
                case "simplify":
                    Fields(fields, 2);
                    return JumperBendOperations.Simplify(draft, Number(fields[1]));
                case "path":
                    Fields(fields, 2);
                    if (fields[1] != "polyline" && fields[1] != "legacy")
                        throw new ArgumentException("Path mode is polyline or legacy.");
                    return JumperEditValue.WithPathMode(draft, fields[1] == "polyline");
                case "split":
                    Fields(fields, 3);
                    return SplitPolyline(workspace, draft, Index(fields[1]), Number(fields[2]));
                default:
                    throw new ArgumentException("Unknown explicit bend command: " + fields[0]);
            }
        }
        private static BreadboardJumper SplitPolyline(BreadboardWorkspace workspace, BreadboardJumper draft, int segment, double fraction)
        {
            if (!draft.ExactPolyline || fraction <= 0 || fraction >= 1)
                throw new ArgumentException("split requires direct polyline mode and a fraction strictly between zero and one.");
            var path = JumperAuthoredPath.Rounded(workspace, draft);
            if (segment >= path.Count - 1)
                throw new ArgumentException("Polyline segment index is outside the retained path.");
            var a = path[segment];
            var b = path[segment + 1];
            double wx = a.X + (b.X - a.X) * fraction;
            double wy = a.Y + (b.Y - a.Y) * fraction;
            double wz = a.Z + (b.Z - a.Z) * fraction;
            BreadboardInstance board;
            if (!workspace.TryGet(draft.Start.BoardId, out board))
                throw new ArgumentException("Polyline start-board frame does not exist.");
            double x, y, z;
            board.WorldToLocal(wx, wy, wz, out x, out y, out z);
            return JumperBendOperations.Insert(draft, segment, new WireRoutePoint(x, y, z));
        }
        public static string Help =>
            "One command at a time; SI metres/radians; indices are zero-based. All point coordinates are START-BOARD-LOCAL. Only a draft is changed.\n" +
            "insert|index|x|y|z ; replace|index|x|y|z ; remove|index ; move|from|to\n" +
            "translate|dx|dy|dz ; height|z ; rotate|pivotX|pivotY|pivotZ|radians\n" +
            "mirror-x|localY (reflect across line parallel to X) ; mirror-y|localX ; reverse\n" +
            "simplify|tolerance_m (local control removal only, no global deviation guarantee)\n" +
            "path|polyline (direct segments, no extra lifts/rounding) ; path|legacy (rounded anchors or automatic when empty)\n" +
            "split|segment|fraction (polyline only, adds collinear anchor without intentional shape change)\n" +
            "Mode changes alter path interpretation, not conductor length, resistance or inductance. Always reprepare/check after a command.";
    }
}
