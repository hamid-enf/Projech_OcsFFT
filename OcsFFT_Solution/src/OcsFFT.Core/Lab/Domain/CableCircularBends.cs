using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class CableCircularBend
    {
        public int Vertex { get; internal set; }
        public double Radius { get; internal set; }
        public double SweepRadians { get; internal set; }
        public double TangentCut { get; internal set; }
        public BenchCablePoint Centre { get; internal set; }
        public BenchCablePoint Entry { get; internal set; }
        public BenchCablePoint Exit { get; internal set; }
        public int Chords { get; internal set; }
        public double MaximumSagitta { get; internal set; }
    }
    public sealed class CableBendIssue
    {
        public int Vertex { get; internal set; }
        public string Reason { get; internal set; }
        public double AvailableTangentCut { get; internal set; }
        public double RequiredTangentCut { get; internal set; }
    }
    public sealed class CableBendPlan
    {
        public IReadOnlyList<BenchCablePoint> Points { get; internal set; }
        public IReadOnlyList<CableCircularBend> Bends { get; internal set; }
        public IReadOnlyList<CableBendIssue> Issues { get; internal set; }
        public double OriginalLength { get; internal set; }
        public double AnalyticLength { get; internal set; }
        public double ChordLength { get; internal set; }
        public double RequestedRadius { get; internal set; }
        public double ChordTolerance { get; internal set; }
        public bool AllCornersRounded => Issues.Count==0;
        public string ToText()
        {
            var b=new StringBuilder("CIRCULAR BEND CANDIDATE · PREVIEW, NOT AN AUTHORED ROUTE EDIT\n");
            b.Append("Requested radius ").Append(CablePathProfile.F(RequestedRadius*1000)).Append(" mm · chord tolerance ").Append(CablePathProfile.F(ChordTolerance*1000)).AppendLine(" mm");
            b.Append("Original length ").Append(CablePathProfile.F(OriginalLength*1000)).Append(" mm · analytic candidate ").Append(CablePathProfile.F(AnalyticLength*1000))
                .Append(" mm · sampled chords ").Append(CablePathProfile.F(ChordLength*1000)).AppendLine(" mm");
            b.Append("Rounded corners ").Append(Bends.Count).Append(" · unrounded/refused ").Append(Issues.Count).AppendLine();
            foreach(var arc in Bends)
            {
                b.Append("vertex ").Append(arc.Vertex).Append(" · radius ").Append(CablePathProfile.F(arc.Radius*1000)).Append(" mm · sweep ")
                    .Append(CablePathProfile.F(arc.SweepRadians*180/Math.PI)).Append(" deg · ").Append(arc.Chords).Append(" chords · sagitta ")
                    .Append(CablePathProfile.F(arc.MaximumSagitta*1000)).AppendLine(" mm");
            }
            foreach(var issue in Issues)
            {
                b.Append("UNROUNDED vertex ").Append(issue.Vertex).Append(": ").Append(issue.Reason).Append(" · available cut ")
                    .Append(CablePathProfile.F(issue.AvailableTangentCut*1000)).Append(" mm · required ").Append(CablePathProfile.F(issue.RequiredTangentCut*1000)).AppendLine(" mm");
            }
            b.AppendLine("Adjacent corners each use at most 45% of a segment, so tangent cuts cannot overlap. A too-tight corner is retained/reported, never silently rounded below the requested radius.");
            b.AppendLine("Straight portions use a numerical angular tolerance. Circular arcs are geometric targets; rendered chords are approximations. This does not enforce cable material bend ratings or certify connector mechanics.");
            return b.ToString();
        }
    }
    public static class CableCircularBends
    {
        public static CableBendPlan Create(IReadOnlyList<BenchCablePoint> points,double radius,double chordTolerance,int maximumPoints=10000,CancellationToken cancellation=default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            var original=CableGeometry.Snapshot(points);
            if(!double.IsFinite(radius)||radius<1e-6||radius>.1||!double.IsFinite(chordTolerance)||chordTolerance<=0||chordTolerance>.01)
                throw new ArgumentException("Bend radius must be 1 um..100 mm and chord tolerance finite/positive, at most 10 mm.");
            if(maximumPoints<2||maximumPoints>10000)
                throw new ArgumentException("Circular bend output requires a 2..10000 vertex budget.");
            var clean=CableGeometry.WithoutConsecutiveDuplicates(original);
            var output=new List<BenchCablePoint>();
            var arcs=new List<CableCircularBend>();
            var issues=new List<CableBendIssue>();
            double originalLength=CableGeometry.PolylineLength(original);
            double analyticLength=originalLength;
            if(clean.Count<2)
            {
                issues.Add(new CableBendIssue {Vertex=0,Reason="Zero-length input has no cable tangent."});
                return new CableBendPlan {Points=original.AsReadOnly(),Bends=arcs.AsReadOnly(),Issues=issues.AsReadOnly(),RequestedRadius=radius,ChordTolerance=chordTolerance};
            }
            if(CableGeometry.Distance(clean[0],clean[clean.Count-1])<=1e-7)
                issues.Add(new CableBendIssue {Vertex=0,Reason="Closed-path endpoint join is retained, not rounded; no complete bend-radius claim."});
            Append(output,clean[0],maximumPoints);
            for(int i=1;i<clean.Count-1;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var a=clean[i-1];
                var vertex=clean[i];
                var c=clean[i+1];
                double incoming=CableGeometry.Distance(a,vertex);
                double outgoing=CableGeometry.Distance(vertex,c);
                var u=CableGeometry.Unit(CableGeometry.Subtract(vertex,a));
                var v=CableGeometry.Unit(CableGeometry.Subtract(c,vertex));
                double dot=Math.Clamp(CableGeometry.Dot(u,v),-1,1);
                double angle=Math.Atan2(CableGeometry.Length(CableGeometry.Cross(u,v)),dot);
                if(angle<1e-6)
                {
                    Append(output,vertex,maximumPoints);
                    continue;
                }
                double available=.45*Math.Min(incoming,outgoing);
                if(angle>Math.PI-1e-5)
                {
                    issues.Add(new CableBendIssue {Vertex=i,Reason="Near reversal has no finite supported tangent fillet.",AvailableTangentCut=available,RequiredTangentCut=double.PositiveInfinity});
                    Append(output,vertex,maximumPoints);
                    continue;
                }
                double cut=radius*Math.Tan(angle/2);
                if(cut>available*(1+1e-12))
                {
                    issues.Add(new CableBendIssue {Vertex=i,Reason="Adjacent segment length cannot fit the requested radius.",AvailableTangentCut=available,RequiredTangentCut=cut});
                    Append(output,vertex,maximumPoints);
                    continue;
                }
                var entry=CableGeometry.Subtract(vertex,CableGeometry.Scale(u,cut));
                var exit=CableGeometry.Add(vertex,CableGeometry.Scale(v,cut));
                var inward=CableGeometry.Unit(CableGeometry.Subtract(v,CableGeometry.Scale(u,dot)));
                var centre=CableGeometry.Add(entry,CableGeometry.Scale(inward,radius));
                var radial=CableGeometry.Scale(inward,-1);
                double maximumStep=Math.Min(Math.PI/18,2*Math.Acos(Math.Clamp(1-chordTolerance/radius,-1,1)));
                if(maximumStep<1e-8)
                    throw new ArgumentException("Requested chord tolerance is below supported numerical angular resolution.");
                int subdivisions=Math.Max(1,(int)Math.Ceiling(angle/maximumStep));
                if((long)output.Count+subdivisions+1>maximumPoints)
                    throw new ArgumentException("Circular bend candidate exceeds vertex budget; no partial candidate returned.");
                Append(output,entry,maximumPoints);
                for(int step=1;step<subdivisions;step++)
                {
                    double phi=angle*step/subdivisions;
                    var offset=CableGeometry.Add(CableGeometry.Scale(radial,Math.Cos(phi)),CableGeometry.Scale(u,Math.Sin(phi)));
                    var p=CableGeometry.Add(centre,CableGeometry.Scale(offset,radius));
                    CableGeometry.ValidatePoint(p);
                    Append(output,p,maximumPoints);
                }
                Append(output,exit,maximumPoints);
                double sagitta=radius*(1-Math.Cos(angle/subdivisions/2));
                arcs.Add(new CableCircularBend
                {
                    Vertex=i,
                    Radius=radius,
                    SweepRadians=angle,
                    TangentCut=cut,
                    Centre=centre,
                    Entry=entry,
                    Exit=exit,
                    Chords=subdivisions,
                    MaximumSagitta=sagitta
                });
                analyticLength+=radius*angle-2*cut;
            }
            cancellation.ThrowIfCancellationRequested();
            Append(output,clean[clean.Count-1],maximumPoints);
            output[0]=original[0];
            output[output.Count-1]=original[original.Count-1];
            return new CableBendPlan
            {
                Points=output.AsReadOnly(),
                Bends=arcs.AsReadOnly(),
                Issues=issues.AsReadOnly(),
                OriginalLength=originalLength,
                AnalyticLength=analyticLength,
                ChordLength=CableGeometry.PolylineLength(output),
                RequestedRadius=radius,
                ChordTolerance=chordTolerance
            };
        }
        private static void Append(List<BenchCablePoint> points,BenchCablePoint p,int maximum)
        {
            CableGeometry.ValidatePoint(p);
            if(points.Count>0&&CableGeometry.Distance(points[points.Count-1],p)<1e-12)
                return;
            if(points.Count>=maximum)
                throw new ArgumentException("Cable candidate output budget exceeded.");
            points.Add(p);
        }
    }
}
