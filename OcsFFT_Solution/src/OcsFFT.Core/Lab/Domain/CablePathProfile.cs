using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class CableCornerProfile
    {
        public int Vertex { get; internal set; }
        public BenchCablePoint Position { get; internal set; }
        public double TurnDegrees { get; internal set; }
        public double IncomingLength { get; internal set; }
        public double OutgoingLength { get; internal set; }
        public double SampleCircumradius { get; internal set; }
        public bool BelowRequestedRadius { get; internal set; }
    }
    public sealed class CablePathProfile
    {
        public string Id { get; private set; }
        public IReadOnlyList<BenchCablePoint> Points { get; private set; }
        public IReadOnlyList<CableCornerProfile> Corners { get; private set; }
        public double LengthMetres { get; private set; }
        public double ChordMetres { get; private set; }
        public double PlanarLengthMetres { get; private set; }
        public double ExcessLengthMetres => Math.Max(0,LengthMetres-ChordMetres);
        public double? LengthToChordRatio => ChordMetres>1e-12?LengthMetres/ChordMetres:(double?)null;
        public double RequestedBendRadius { get; private set; }
        public BenchCablePoint Minimum { get; private set; }
        public BenchCablePoint Maximum { get; private set; }
        public int DuplicateVertices { get; private set; }
        public int RadiusWarnings { get; private set; }
        public double? SampleMinimumRadius { get; private set; }
        private CablePathProfile()
        {
        }
        public static CablePathProfile Analyze(string id,IReadOnlyList<BenchCablePoint> points,double requestedRadius)
        {
            if(string.IsNullOrWhiteSpace(id)||!double.IsFinite(requestedRadius)||requestedRadius<0||requestedRadius>.1)
                throw new ArgumentException("Invalid cable profile ID or requested bend radius.");
            var copy=CableGeometry.Snapshot(points);
            var first=copy[0];
            double minX=first.X,minY=first.Y,minZ=first.Z,maxX=first.X,maxY=first.Y,maxZ=first.Z;
            double length=0,planar=0;
            int duplicates=0;
            for(int i=0;i<copy.Count;i++)
            {
                var p=copy[i];
                minX=Math.Min(minX,p.X);
                minY=Math.Min(minY,p.Y);
                minZ=Math.Min(minZ,p.Z);
                maxX=Math.Max(maxX,p.X);
                maxY=Math.Max(maxY,p.Y);
                maxZ=Math.Max(maxZ,p.Z);
                if(i==0)
                    continue;
                var delta=CableGeometry.Subtract(p,copy[i-1]);
                double segment=CableGeometry.Length(delta);
                length+=segment;
                planar+=Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y);
                if(segment<=1e-12)
                    duplicates++;
            }
            var corners=new List<CableCornerProfile>();
            var clean=CableGeometry.WithoutConsecutiveDuplicates(copy);
            double minimum=double.PositiveInfinity;
            int warnings=0;
            for(int i=1;i<clean.Count-1;i++)
            {
                double angle=CableGeometry.Turn(clean[i-1],clean[i],clean[i+1]);
                if(angle<1e-7)
                    continue;
                double radius=CableGeometry.Circumradius(clean[i-1],clean[i],clean[i+1]);
                bool below=requestedRadius>0&&radius<requestedRadius*(1-1e-8);
                if(below)
                    warnings++;
                minimum=Math.Min(minimum,radius);
                corners.Add(new CableCornerProfile
                {
                    Vertex=i,
                    Position=clean[i],
                    TurnDegrees=angle*180/Math.PI,
                    IncomingLength=CableGeometry.Distance(clean[i-1],clean[i]),
                    OutgoingLength=CableGeometry.Distance(clean[i],clean[i+1]),
                    SampleCircumradius=radius,
                    BelowRequestedRadius=below
                });
            }
            return new CablePathProfile
            {
                Id=id,
                Points=copy.AsReadOnly(),
                Corners=corners.AsReadOnly(),
                LengthMetres=length,
                ChordMetres=CableGeometry.Distance(copy[0],copy[copy.Count-1]),
                PlanarLengthMetres=planar,
                Minimum=new BenchCablePoint(minX,minY,minZ),
                Maximum=new BenchCablePoint(maxX,maxY,maxZ),
                RequestedBendRadius=requestedRadius,
                DuplicateVertices=duplicates,
                RadiusWarnings=warnings,
                SampleMinimumRadius=double.IsFinite(minimum)?minimum:(double?)null
            };
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine("CABLE PATH PROFILE · GEOMETRY ONLY");
            text.Append(Id).Append(" · vertices ").Append(Points.Count).Append(" · duplicates ").Append(DuplicateVertices).AppendLine();
            text.Append("3D length ").Append(Mm(LengthMetres)).Append(" mm · XY length ").Append(Mm(PlanarLengthMetres)).AppendLine(" mm");
            text.Append("Endpoint chord ").Append(Mm(ChordMetres)).Append(" mm · excess over chord ").Append(Mm(ExcessLengthMetres)).AppendLine(" mm");
            text.Append("Length/chord ").Append(LengthToChordRatio.HasValue?F(LengthToChordRatio.Value):"undefined: coincident endpoints").AppendLine();
            text.Append("Requested radius ").Append(Mm(RequestedBendRadius)).Append(" mm · sampled radius warnings ").Append(RadiusWarnings).AppendLine();
            text.AppendLine("Corner indices refer to the duplicate-normalized polyline, not persisted control-point indices.");
            foreach(var c in Corners)
            {
                text.Append("vertex ").Append(c.Vertex).Append(" · turn ").Append(F(c.TurnDegrees)).Append(" deg · triple circumradius ")
                    .Append(double.IsFinite(c.SampleCircumradius)?Mm(c.SampleCircumradius)+" mm":"straight/unbounded")
                    .Append(c.BelowRequestedRadius?" · BELOW REQUEST":"").AppendLine();
            }
            text.AppendLine("A polyline has sharp vertices. Triple-point circumradius is a sampling diagnostic, NOT the actual minimum curvature of an insulation tube.");
            text.AppendLine("Excess over endpoint chord is not proven free slack, tension, installed cut length or conductor electrical length. No solver R/L values are changed.");
            return text.ToString();
        }
        public string PointsCsv()
        {
            var b=new StringBuilder("# Cable presentation path; metres; not electrical conductor length\n");
            b.Append("# id=").Append(Csv(Id)).AppendLine();
            b.AppendLine("vertex,x_m,y_m,z_m,arclength_m");
            double along=0;
            for(int i=0;i<Points.Count;i++)
            {
                if(i>0)
                    along+=CableGeometry.Distance(Points[i-1],Points[i]);
                var p=Points[i];
                b.Append(i).Append(',').Append(F(p.X)).Append(',').Append(F(p.Y)).Append(',').Append(F(p.Z)).Append(',').Append(F(along)).AppendLine();
            }
            return b.ToString();
        }
        internal static string Csv(string value)
        {
            string trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0)
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        internal static string F(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
        private static string Mm(double value)
        {
            return (value*1000).ToString("G7",CultureInfo.InvariantCulture);
        }
    }
}
