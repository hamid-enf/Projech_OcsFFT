using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Rigid workspace geometry shared by retained drag, nudge and rotation.</summary>
    public static class PhysicalMountGeometry
    {
        public const double WorkspaceHalfSize=.5;
        public static Placement RequirePose(Placement pose)
        {
            return new Placement(pose.X,pose.Y,pose.Z,pose.RotationRadians);
        }
        public static double AngleDifference(double first,double second)
        {
            if(!double.IsFinite(first)||!double.IsFinite(second))
                throw new ArgumentException("Finite represented orientations required.");
            double firstCosine=Math.Cos(first);
            double firstSine=Math.Sin(first);
            double secondCosine=Math.Cos(second);
            double secondSine=Math.Sin(second);
            return Math.Atan2(firstSine*secondCosine-firstCosine*secondSine,
                firstCosine*secondCosine+firstSine*secondSine);
        }
        public static double PlanarDistance(Placement first,Placement second)
        {
            RequirePose(first);
            RequirePose(second);
            double x=first.X-second.X;
            double y=first.Y-second.Y;
            double scale=Math.Max(Math.Abs(x),Math.Abs(y));
            if(!double.IsFinite(scale))
                throw new ArgumentException("Placement separation is not representable.");
            if(scale==0) return 0;
            double value=scale*Math.Sqrt((x/scale)*(x/scale)+(y/scale)*(y/scale));
            if(!double.IsFinite(value))
                throw new ArgumentException("Placement separation exceeds represented geometry.");
            return value;
        }
        public static IsolatedPackagePoint ToWorld(Placement pose,IsolatedPackagePoint point)
        {
            RequirePose(pose);
            double angle=pose.RotationRadians;
            double cosine=Math.Cos(angle);
            double sine=Math.Sin(angle);
            return new IsolatedPackagePoint(pose.X+point.X*cosine-point.Y*sine,
                pose.Y+point.X*sine+point.Y*cosine,pose.Z+point.Z);
        }
        public static IsolatedPackagePoint ToLocal(Placement pose,IsolatedPackagePoint point)
        {
            RequirePose(pose);
            double angle=pose.RotationRadians;
            double cosine=Math.Cos(angle);
            double sine=Math.Sin(angle);
            double x=point.X-pose.X;
            double y=point.Y-pose.Y;
            return new IsolatedPackagePoint(x*cosine+y*sine,-x*sine+y*cosine,point.Z-pose.Z);
        }
        public static bool ContainsCentre(BreadboardInstance board,Placement pose)
        {
            if(board==null) throw new ArgumentNullException(nameof(board));
            RequirePose(pose);
            board.WorldToLocal(pose.X,pose.Y,pose.Z,out double x,out double y,out _);
            return Math.Abs(x)<=board.Definition.WidthM*.5&&
                Math.Abs(y)<=board.Definition.DepthM*.5;
        }
        public static BreadboardInstance Destination(LabProject project,Placement pose,BoardId preferred)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            RequirePose(pose);
            var matches=project.Breadboards.Boards.Where(b=>ContainsCentre(b,pose))
                .OrderBy(b=>b.Id.Value,StringComparer.Ordinal).ToArray();
            var chosen=matches.FirstOrDefault(b=>b.Id==preferred);
            if(chosen!=null) return chosen;
            if(matches.Length==0) return null;
            if(matches.Length==1) return matches[0];
            throw new ArgumentException("Drop is over overlapping boards. Select the intended destination board explicitly.");
        }
        public static void RequireWorkspace(ProjectPhysicalPart part,Placement pose)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            RequirePose(pose);
            var box=ProjectPhysicalEnvelope.Create(part,pose);
            if(box.MinX< -WorkspaceHalfSize||box.MaxX>WorkspaceHalfSize||
                box.MinY< -WorkspaceHalfSize||box.MaxY>WorkspaceHalfSize||
                box.MinZ< -WorkspaceHalfSize||box.MaxZ>WorkspaceHalfSize)
                throw new ArgumentException("The complete package/carrier envelope must stay inside the supported workspace.");
            foreach(string pin in part.Pins)
            {
                var point=ToWorld(pose,part.LocalEndpoint(pin));
                if(Math.Abs(point.X)>WorkspaceHalfSize||Math.Abs(point.Y)>WorkspaceHalfSize||
                    Math.Abs(point.Z)>WorkspaceHalfSize)
                    throw new ArgumentException("The complete terminal inventory must stay inside the supported workspace: "+pin);
            }
        }
        public static IReadOnlyDictionary<string,BreadboardContactLocation> ExactTargets(
            LabProject project,ComponentInstanceId owner,BoardId boardId,Placement pose,bool independentStrips=true)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var part=project.PhysicalParts.Require(owner);
            RequireWorkspace(part,pose);
            if(!project.Breadboards.TryGet(boardId,out var board))
                throw new ArgumentException("Exact movement requires the actual destination board.");
            var targets=new Dictionary<string,BreadboardContactLocation>(StringComparer.Ordinal);
            var apertures=new HashSet<BreadboardContactLocation>();
            var strips=new HashSet<NetId>();
            foreach(string pin in part.Pins)
            {
                var point=ToWorld(pose,part.LocalEndpoint(pin));
                board.WorldToLocal(point.X,point.Y,point.Z,out double x,out double y,out _);
                if(!board.Definition.TryGetContactLocation(x,y,boardId,out var contact))
                    throw new ArgumentException("Requested rigid pose misses an actual destination hole: "+pin);
                if(!apertures.Add(contact))
                    throw new ArgumentException("Requested pose assigns two device terminals to one aperture.");
                if(independentStrips&&!strips.Add(contact.StripId))
                    throw new ArgumentException("Requested pose would short device terminals on a common copper strip.");
                targets.Add(pin,contact);
            }
            return new ReadOnlyDictionary<string,BreadboardContactLocation>(targets);
        }
        public static double Insertion(LabProject project,ComponentInstanceId owner,BoardId boardId,Placement pose)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            if(!project.Breadboards.TryGet(boardId,out var board))
                throw new ArgumentException("Insertion depth requires an existing actual board.");
            var part=project.PhysicalParts.Require(owner);
            double? insertion=null;
            double minimum=double.PositiveInfinity;
            double maximum=double.NegativeInfinity;
            foreach(string pin in part.Pins)
            {
                var point=ToWorld(pose,part.LocalEndpoint(pin));
                board.WorldToLocal(point.X,point.Y,point.Z,out _,out _,out double z);
                double depth=-z;
                if(!double.IsFinite(depth)||depth<ProjectPhysicalSeating.MinimumInsertion-1e-10||
                    depth>ProjectPhysicalSeating.MaximumInsertion+1e-10)
                    throw new ArgumentException("Requested pose has unsupported actual terminal insertion: "+pin);
                minimum=Math.Min(minimum,depth);
                maximum=Math.Max(maximum,depth);
                if(maximum-minimum>ProjectPhysicalSeating.PositionTolerance)
                    throw new ArgumentException("Requested fixed terminal pattern has inconsistent insertion depths.");
                if(!insertion.HasValue) insertion=depth;
            }
            if(!insertion.HasValue) throw new ArgumentException("A mounted part needs actual explicit terminals.");
            return Math.Clamp(insertion.Value,ProjectPhysicalSeating.MinimumInsertion,ProjectPhysicalSeating.MaximumInsertion);
        }
    }
}
