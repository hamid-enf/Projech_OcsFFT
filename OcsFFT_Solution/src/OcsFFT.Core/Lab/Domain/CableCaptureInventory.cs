using System;
using System.Collections.Generic;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class CableCaptureInventoryRow
    {
        public string CaptureId { get; internal set; }
        public string AuthoredRouteId { get; internal set; }
        public int Vertices { get; internal set; }
        public double LengthMetres { get; internal set; }
        public double RadiusMetres { get; internal set; }
        public double TerminalAccessMetres { get; internal set; }
        public BenchCablePoint Minimum { get; internal set; }
        public BenchCablePoint Maximum { get; internal set; }
        public bool AmbiguousAuthoredMapping { get; internal set; }
    }
    public sealed class CableCaptureInventory
    {
        public IReadOnlyList<CableCaptureInventoryRow> Rows { get; private set; }
        public bool CaptureComplete { get; private set; }
        public string CaptureFailure { get; private set; }
        public int BodyCount { get; private set; }
        public int TotalVertices { get; private set; }
        public double SumCapturedPartLengths { get; private set; }
        public int ExplicitlyMappedParts { get; private set; }
        public int AmbiguousParts { get; private set; }
        private IReadOnlyList<CableGeometryEntry> _entries;
        private IReadOnlyList<BenchCableObstacle> _bodies;
        internal static CableCaptureInventory Create(IReadOnlyList<CableGeometryEntry> entries,IReadOnlyList<BenchCableObstacle> bodies,bool complete,string failure)
        {
            var counts=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var entry in entries)
                if(!string.IsNullOrEmpty(entry.AuthoredRouteId))
                {
                    int count;
                    counts.TryGetValue(entry.AuthoredRouteId,out count);
                    counts[entry.AuthoredRouteId]=count+1;
                }
            var rows=new List<CableCaptureInventoryRow>();
            var report=new CableCaptureInventory {CaptureComplete=complete,CaptureFailure=failure,BodyCount=bodies.Count,_entries=entries,_bodies=bodies};
            foreach(var entry in entries)
            {
                var first=entry.Points[0];
                double minX=first.X,minY=first.Y,minZ=first.Z,maxX=first.X,maxY=first.Y,maxZ=first.Z;
                foreach(var point in entry.Points)
                {
                    minX=Math.Min(minX,point.X); minY=Math.Min(minY,point.Y); minZ=Math.Min(minZ,point.Z);
                    maxX=Math.Max(maxX,point.X); maxY=Math.Max(maxY,point.Y); maxZ=Math.Max(maxZ,point.Z);
                }
                bool mapped=!string.IsNullOrEmpty(entry.AuthoredRouteId);
                bool ambiguous=mapped&&counts[entry.AuthoredRouteId]>1;
                double length=CableGeometry.PolylineLength(entry.Points);
                rows.Add(new CableCaptureInventoryRow
                {
                    CaptureId=entry.Id,AuthoredRouteId=entry.AuthoredRouteId,Vertices=entry.Points.Count,LengthMetres=length,
                    RadiusMetres=entry.InsulationRadius,TerminalAccessMetres=entry.TerminalAccess,
                    Minimum=new BenchCablePoint(minX,minY,minZ),Maximum=new BenchCablePoint(maxX,maxY,maxZ),AmbiguousAuthoredMapping=ambiguous
                });
                report.TotalVertices+=entry.Points.Count;
                report.SumCapturedPartLengths+=length;
                if(mapped) report.ExplicitlyMappedParts++;
                if(ambiguous) report.AmbiguousParts++;
            }
            report.Rows=rows.AsReadOnly();
            return report;
        }
        public string ToText()
        {
            var text=new StringBuilder("CAPTURED CABLE IDENTITY INVENTORY\n");
            text.Append("Capture complete ").Append(CaptureComplete).Append("; bodies ").Append(BodyCount).Append("; path parts ")
                .Append(Rows.Count).Append("; vertices ").Append(TotalVertices).AppendLine();
            text.Append("Explicit authored mappings ").Append(ExplicitlyMappedParts).Append("; ambiguous mapped parts ").Append(AmbiguousParts).AppendLine();
            text.Append("Sum captured PART lengths ").Append(CablePathProfile.F(SumCapturedPartLengths)).AppendLine(" m; NOT a unique cable bill or electrical conductor length");
            if(!string.IsNullOrEmpty(CaptureFailure)) text.Append("INCOMPLETE: ").AppendLine(CaptureFailure);
            foreach(var row in Rows)
            {
                text.Append(row.CaptureId).Append(" -> ").Append(row.AuthoredRouteId??"unmapped rendered part")
                    .Append(row.AmbiguousAuthoredMapping?" [AMBIGUOUS]":"").Append("; ").Append(row.Vertices).Append(" vertices; ")
                    .Append(CablePathProfile.F(row.LengthMetres)).Append(" m; radius ").Append(CablePathProfile.F(row.RadiusMetres)).AppendLine(" m");
            }
            text.AppendLine("Only an explicit unique authored identity whose coordinates/radius match the source is eligible for original-path exclusion. Similar points, common endpoints or net membership never identify a route.");
            text.AppendLine("Rendered parts can overlap or be split for reservations/strain relief. Unknown identities remain peer obstacles, not implicit exclusions. This inventory does not assert every physical object has an exact solid model.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Captured scene inventory; route-part identity is rebuild-local, authored identity explicit; not a cable bill\n");
            csv.Append("# capture_complete=").Append(CaptureComplete).Append(",failure=").Append(CablePathProfile.Csv(CaptureFailure??"")).AppendLine();
            csv.AppendLine("capture_id,authored_route_id,ambiguous_mapping,vertices,length_m,radius_m,terminal_access_m,min_x_m,min_y_m,min_z_m,max_x_m,max_y_m,max_z_m");
            foreach(var row in Rows)
                csv.Append(CablePathProfile.Csv(row.CaptureId)).Append(',').Append(CablePathProfile.Csv(row.AuthoredRouteId??"")).Append(',')
                    .Append(row.AmbiguousAuthoredMapping).Append(',').Append(row.Vertices).Append(',').Append(CablePathProfile.F(row.LengthMetres)).Append(',')
                    .Append(CablePathProfile.F(row.RadiusMetres)).Append(',').Append(CablePathProfile.F(row.TerminalAccessMetres)).Append(',')
                    .Append(CablePathProfile.F(row.Minimum.X)).Append(',').Append(CablePathProfile.F(row.Minimum.Y)).Append(',').Append(CablePathProfile.F(row.Minimum.Z)).Append(',')
                    .Append(CablePathProfile.F(row.Maximum.X)).Append(',').Append(CablePathProfile.F(row.Maximum.Y)).Append(',').Append(CablePathProfile.F(row.Maximum.Z)).AppendLine();
            csv.AppendLine("# Exact captured centerline vertices, not authored analytic curves");
            csv.AppendLine("capture_id,vertex,x_m,y_m,z_m");
            foreach(var entry in _entries)
                for(int i=0;i<entry.Points.Count;i++)
                {
                    var p=entry.Points[i];
                    csv.Append(CablePathProfile.Csv(entry.Id)).Append(',').Append(i).Append(',').Append(CablePathProfile.F(p.X)).Append(',')
                        .Append(CablePathProfile.F(p.Y)).Append(',').Append(CablePathProfile.F(p.Z)).AppendLine();
                }
            csv.AppendLine("# Conservative body AABBs; vertical interval 0..height, not exact object solids");
            csv.AppendLine("body,left_m,right_m,bottom_m,top_m,height_m,router_block");
            for(int i=0;i<_bodies.Count;i++)
            {
                var b=_bodies[i];
                csv.Append(i).Append(',').Append(CablePathProfile.F(b.Left)).Append(',').Append(CablePathProfile.F(b.Right)).Append(',')
                    .Append(CablePathProfile.F(b.Bottom)).Append(',').Append(CablePathProfile.F(b.Top)).Append(',')
                    .Append(CablePathProfile.F(b.Height)).Append(',').Append(b.Block).AppendLine();
            }
            return csv.ToString();
        }
    }
}
