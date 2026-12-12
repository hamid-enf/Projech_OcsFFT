using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class JumperGeometryProfile
    {
        public string Id { get; private set; }
        public bool HasExplicitBends { get; private set; }
        public bool ExactPolyline { get; private set; }
        public double EndpointSeparationMetres { get; private set; }
        public double ControlPolylineMetres { get; private set; }
        public double RoundedChordMetres { get; private set; }
        public double FinerChordMetres { get; private set; }
        public double ChordRefinementDifference => Math.Abs(FinerChordMetres - RoundedChordMetres);
        public WireRoutePoint Minimum { get; private set; }
        public WireRoutePoint Maximum { get; private set; }
        public IReadOnlyList<WireRoutePoint> Controls { get; private set; }
        public IReadOnlyList<WireRoutePoint> DisplayPath { get; private set; }
        public int CoincidentControlPairs { get; private set; }
        public double? ExplicitCutLengthMetres { get; private set; }
        public double? CutMinusPresentationMetres => HasExplicitBends && ExplicitCutLengthMetres.HasValue ?
            (double?)(ExplicitCutLengthMetres.Value - RoundedChordMetres) : null;
        private JumperGeometryProfile()
        {
        }
        public static JumperGeometryProfile Create(BreadboardWorkspace workspace, BreadboardJumper wire)
        {
            if (workspace == null || wire == null)
                throw new ArgumentNullException();
            var controls = JumperAuthoredPath.ControlPath(workspace, wire);
            var displayed = JumperAuthoredPath.Rounded(workspace, wire);
            var finer = JumperAuthoredPath.Rounded(workspace, wire, 16);
            double minX = controls[0].X, maxX = minX, minY = controls[0].Y, maxY = minY, minZ = controls[0].Z, maxZ = minZ;
            int coincident = 0;
            for (int i = 0; i < controls.Count; i++)
            {
                var p = controls[i];
                minX = Math.Min(minX, p.X);
                minY = Math.Min(minY, p.Y);
                minZ = Math.Min(minZ, p.Z);
                maxX = Math.Max(maxX, p.X);
                maxY = Math.Max(maxY, p.Y);
                maxZ = Math.Max(maxZ, p.Z);
                if (i > 0 && JumperBendOperations.Distance(p, controls[i - 1]) < 1e-9)
                    coincident++;
            }
            return new JumperGeometryProfile
            {
                Id = wire.Id,
                HasExplicitBends = wire.HasAuthoredPath,
                ExactPolyline = wire.ExactPolyline,
                EndpointSeparationMetres = JumperBendOperations.Distance(controls[0], controls[controls.Count - 1]),
                ControlPolylineMetres = JumperAuthoredPath.ChordLength(controls),
                RoundedChordMetres = JumperAuthoredPath.ChordLength(displayed),
                FinerChordMetres = JumperAuthoredPath.ChordLength(finer),
                Minimum = new WireRoutePoint(minX, minY, minZ),
                Maximum = new WireRoutePoint(maxX, maxY, maxZ),
                Controls = controls,
                DisplayPath = displayed,
                CoincidentControlPairs = coincident,
                ExplicitCutLengthMetres = wire.Conductor?.Length.Typ
            };
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        public string ToText()
        {
            var text = new StringBuilder("JUMPER GEOMETRY / ").AppendLine(Id);
            text.AppendLine(ExactPolyline ? "Exact authored polyline: retained vertices connected directly, without injected lifts or corner rounding. Endpoint coordinates follow their board frames." : HasExplicitBends ? "Explicit authored bends: displayed quadratic-corner chord path measured." :
                "NO authored bends: metrics describe a hypothetical lifted path, NOT the scene's obstacle-routed automatic path.");
            text.Append("Endpoint separation ").Append(N(EndpointSeparationMetres)).Append(" m; lifted control polygon ")
                .Append(N(ControlPolylineMetres)).AppendLine(" m");
            text.Append(ExactPolyline ? "Direct polyline length / repeated measurement " : "8/16-sample quadratic rounding chords ").Append(N(RoundedChordMetres)).Append(" / ").Append(N(FinerChordMetres))
                .Append(" m; refinement difference ").Append(N(ChordRefinementDifference)).AppendLine(" m (not an error bound)");
            text.Append("Coincident consecutive controls ").Append(CoincidentControlPairs).AppendLine();
            if (ExplicitCutLengthMetres.HasValue)
                text.Append("Unchanged explicit cut length ").Append(N(ExplicitCutLengthMetres.Value)).AppendLine(" m; no automatic resistance/inductance update from drawn geometry.");
            if (CutMinusPresentationMetres.HasValue)
                text.Append("Cut length minus displayed centerline ").Append(N(CutMinusPresentationMetres.Value)).AppendLine(" m; excludes stripped ends, insertion depth and unknown slack. Not manufacturing acceptance.");
            text.AppendLine(ExactPolyline ?
                "Direct polyline corners are intentionally not smoothed. No minimum bend-radius, fatigue or calibrated conductor-centerline claim follows from storing the vertices." :
                "Presentation corner rounding is quadratic interpolation, NOT a minimum bend-radius certificate, elastic cable mechanics or a calibrated conductor centerline.");
            text.AppendLine("This profile performs NO body/peer clearance, electrical DRC, current-rating or insulation-voltage test. Endpoint contact changes require electrical acknowledgement separately.");
            return text.ToString();
        }
        public string ToCsv()
        {
            string id = Id;
            if (id.Length > 0 && "=+-@".IndexOf(id[0]) >= 0)
                id = "'" + id;
            var text = new StringBuilder("# Presentation geometry only; not a calibrated conductor length or clearance certificate\n");
            text.Append("# jumper,\"").Append(id.Replace("\"", "\"\"")).AppendLine("\"");
            text.Append("# path_mode,").AppendLine(ExactPolyline ? "polyline" : "legacy");
            text.AppendLine("explicit_bends,endpoint_separation_m,control_length_m,rounded_chord_m,finer_chord_m,refinement_difference_m,coincident_control_pairs,explicit_cut_length_m");
            text.Append(HasExplicitBends ? 1 : 0).Append(',').Append(N(EndpointSeparationMetres)).Append(',').Append(N(ControlPolylineMetres)).Append(',')
                .Append(N(RoundedChordMetres)).Append(',').Append(N(FinerChordMetres)).Append(',').Append(N(ChordRefinementDifference)).Append(',')
                .Append(CoincidentControlPairs).Append(',').Append(ExplicitCutLengthMetres.HasValue ? N(ExplicitCutLengthMetres.Value) : "unspecified").AppendLine();
            text.AppendLine("path,vertex,world_x_m,world_y_m,world_z_m");
            foreach (bool rounded in new[] { false, true })
            {
                var points = rounded ? DisplayPath : Controls;
                for (int i = 0; i < points.Count; i++)
                    text.Append(rounded ? (ExactPolyline ? "direct_polyline" : "quadratic_chords") : "control").Append(',').Append(i).Append(',')
                        .Append(N(points[i].X)).Append(',').Append(N(points[i].Y)).Append(',').Append(N(points[i].Z)).AppendLine();
            }
            return text.ToString();
        }
    }
}
