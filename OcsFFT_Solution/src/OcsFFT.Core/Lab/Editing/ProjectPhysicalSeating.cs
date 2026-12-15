using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ProjectPhysicalSeating
    {
        public const double PositionTolerance=.00005;
        public const double MinimumInsertion=.0002;
        public const double MaximumInsertion=.004;
        public static string Failure(CircuitGraph graph,PlacementMap placements,BreadboardWorkspace boards,ProjectPhysicalPartMap parts,BreadboardSeat seat)
        {
            try
            {
                var part=parts.Require(seat.Pin.Owner);
                part.Validate(graph.Component(seat.Pin.Owner));
                if(!placements.TryGet(seat.Pin.Owner,out var pose)) return "Retained physical part has no placement.";
                if(!boards.TryGet(seat.Location.BoardId,out var board)||!board.Definition.TryGetHolePosition(seat.Location,out double x,out double y)) return "Retained physical seat names a missing board/hole.";
                var c=part.Construction();
                if(c.Instrumented?.Connector!=null&&seat.Pin.PinName.EndsWith(".B",StringComparison.Ordinal)) return "Moving connector contacts cannot be seated as fixed breadboard leads.";
                double radius=part.Carrier==null?Radius(c,seat.Pin.PinName):DipBreakoutCarrier.HeaderRadius;
                if(radius>board.Definition.HoleRadiusM) return "Actual retained physical lead exceeds the declared breadboard hole radius.";
                var end=part.LocalEndpoint(seat.Pin.PinName);
                double cosine=Math.Cos(pose.RotationRadians),sine=Math.Sin(pose.RotationRadians);
                double ex=pose.X+end.X*cosine-end.Y*sine,ey=pose.Y+end.X*sine+end.Y*cosine,ez=pose.Z+end.Z;
                board.LocalToWorld(x,y,0,out double hx,out double hy,out double top);
                if(Math.Abs(ex-hx)>PositionTolerance||Math.Abs(ey-hy)>PositionTolerance) return "Saved actual lead endpoint does not align with its persisted physical hole. No generic inline footprint or bent-lead substitute is used.";
                double insertion=top-ez;
                if(insertion<MinimumInsertion-PositionTolerance||insertion>MaximumInsertion+PositionTolerance) return "Actual lead insertion is outside the explicitly supported 0.2..4 mm depth.";
                var envelope=ProjectPhysicalEnvelope.Create(part,pose);
                if(envelope.MinZ<top-PositionTolerance) return "Actual retained body/actuator conservative envelope would intersect the breadboard top.";
                return null;
            }
            catch(ArgumentException ex) { return ex.Message; }
        }
        private static double Radius(AssemblyComponent c,string pin)
        {
            if(c.Analog!=null) return c.Analog.Package.Pins.Single(p=>p.Id==pin).Radius;
            if(c.Instrumented!=null) return c.Instrumented.Package.LeadDiameter*.5;
            if(c.Coupled!=null) return c.Coupled.Package.LeadDiameter*.5;
            if(c.Primitive.HasValue) return .00025;
            throw new ArgumentException("Unknown actual terminal cross section; seating cannot infer its geometry.");
        }
        public static Placement Fit(LabProject project,ComponentInstanceId id,IReadOnlyDictionary<string,BreadboardContactLocation> target,double insertion=.001)
        {
            if(!double.IsFinite(insertion)||insertion<MinimumInsertion||insertion>MaximumInsertion) throw new ArgumentException("Explicit insertion depth must be 0.2..4 mm.");
            var part=project.PhysicalParts.Require(id);
            if(target==null||target.Count!=part.Pins.Count||part.Pins.Any(p=>!target.ContainsKey(p))||target.Values.Distinct().Count()!=target.Count)
                throw new ArgumentException("Exactly one distinct explicit hole for every actual retained package lead required.");
            var boardId=target.Values.First().BoardId;
            if(target.Values.Any(p=>p.BoardId!=boardId)||!project.Breadboards.TryGet(boardId,out var board)) throw new ArgumentException("A rigid retained construction must fit one actual board instance; no bridging flexible-lead model is assumed.");
            var names=part.Pins.ToArray();
            var ends=names.Select(p=>part.LocalEndpoint(p)).ToArray();
            var holes=names.Select(name=> {
                if(!board.Definition.TryGetHolePosition(target[name],out double x,out double y)) throw new ArgumentException("Unknown explicit physical hole: "+target[name]);
                board.LocalToWorld(x,y,-insertion,out double wx,out double wy,out double wz);
                return new IsolatedPackagePoint(wx,wy,wz);
            }).ToArray();
            double localX=ends.Average(p=>p.X),localY=ends.Average(p=>p.Y),localZ=ends.Average(p=>p.Z);
            double worldX=holes.Average(p=>p.X),worldY=holes.Average(p=>p.Y),worldZ=holes.Average(p=>p.Z);
            double dot=0,cross=0;
            for(int i=0;i<ends.Length;i++)
            {
                double ax=ends[i].X-localX,ay=ends[i].Y-localY;
                double bx=holes[i].X-worldX,by=holes[i].Y-worldY;
                dot+=ax*bx+ay*by;
                cross+=ax*by-ay*bx;
            }
            if(Math.Abs(dot)+Math.Abs(cross)<1e-16) throw new ArgumentException("Actual package/hole pattern cannot determine a rigid planar placement.");
            double angle=Math.Atan2(cross,dot),co=Math.Cos(angle),si=Math.Sin(angle);
            var pose=new Placement(worldX-localX*co+localY*si,worldY-localX*si-localY*co,worldZ-localZ,angle);
            var placements=new PlacementMap();
            foreach(var owner in project.Placements.Ids)
                if(project.Placements.TryGet(owner,out var saved)) placements.Set(owner,saved);
            placements.Set(id,pose);
            foreach(string pin in names)
            {
                var seat=new BreadboardSeat(PinId.Of(id,pin),target[pin]);
                string failure=Failure(project.Graph,placements,project.Breadboards,project.PhysicalParts,seat);
                if(failure!=null) throw new ArgumentException(pin+": "+failure+" Rigid fit refused; no package stretching, lead bending or topology repair performed.");
            }
            return pose;
        }
        public static LabProject Seat(LabProject source,ComponentInstanceId id,IReadOnlyDictionary<string,BreadboardContactLocation> target,double insertion=.001)
        {
            var pose=Fit(source,id,target,insertion);
            var next=ProjectPhysicalEdits.Copy(source);
            var candidateEnvelope=ProjectPhysicalEnvelope.Create(next.PhysicalParts.Require(id),pose);
            foreach(var other in next.PhysicalParts.Ids)
            {
                if(other==id||!next.Placements.TryGet(other,out var otherPose)) continue;
                if(candidateEnvelope.Intersects(ProjectPhysicalEnvelope.Create(next.PhysicalParts.Require(other),otherPose)))
                    throw new ArgumentException("Package/carrier body would intersect existing part: "+other);
            }
            foreach(var location in target.Values)
            {
                if(next.BreadboardSeats.Seats.Any(s=>s.Pin.Owner!=id&&s.Location.Equals(location))||next.Breadboards.IsJumperHoleOccupied(location)||next.DcSupply.IsOccupied(location)||next.Generator.IsOccupied(location)||next.Scope.IsOccupied(location))
                    throw new ArgumentException("Explicit seating target is already occupied: "+location);
            }
            next.BreadboardSeats.RemoveComponent(id);
            next.Placements.Set(id,pose);
            foreach(var pair in target)
            {
                var pin=PinId.Of(id,pair.Key);
                if(next.Graph.NetOf(pin).IsEmpty)
                {
                    var net=new NetId("terminal.physical-seat."+pin.Value);
                    if(next.Graph.Net(net)!=null) throw new ArgumentException("Unconnected physical terminal would collide with an existing logical net identity.");
                    next.Graph.AddNet(net,false);
                    next.Graph.Connect(pin,net);
                }
                next.BreadboardSeats.Seat(pin,pair.Value);
            }
            next.Breadboards.Mount(id,target.Values.First().BoardId);
            foreach(var route in next.WireRoutes.Routes.Where(r=>r.StartPin.Owner==id||r.EndPin.Owner==id).ToArray()) next.WireRoutes.Remove(route.Id);
            next.State=null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            return ProjectPhysicalEdits.Copy(next);
        }
        public static LabProject Detach(LabProject source,ComponentInstanceId id)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            next.PhysicalParts.Require(id);
            if(next.BreadboardSeats.RemoveComponent(id)==0) throw new ArgumentException("Selected retained physical component has no actual board seating.");
            next.Breadboards.Unmount(id);
            next.State=null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            return ProjectPhysicalEdits.Copy(next);
        }
        public static IReadOnlyDictionary<string,BreadboardContactLocation> Parse(LabProject project,ComponentInstanceId id,BoardId boardId,string text)
        {
            if(text==null||text.Length>16384||!project.Breadboards.TryGet(boardId,out var board)) throw new ArgumentException("Existing actual board and bounded explicit package-hole assignment required.");
            var part=project.PhysicalParts.Require(id);
            var result=new Dictionary<string,BreadboardContactLocation>(StringComparer.Ordinal);
            foreach(string row in text.Replace("\r","").Split('\n').Select(r=>r.Trim()).Where(r=>r.Length>0&&!r.StartsWith("#",StringComparison.Ordinal)))
            {
                var fields=row.Split(',').Select(r=>r.Trim()).ToArray();
                if(fields.Length!=3||!part.Pins.Contains(fields[0])||!int.TryParse(fields[2],NumberStyles.None,CultureInfo.InvariantCulture,out int position)) throw new ArgumentException("Seat row is exact-pin,strip-id,zero-based-position.");
                var strip=board.Definition.FindStrip(fields[1])??throw new ArgumentException("Unknown actual board strip: "+fields[1]);
                var location=new BreadboardContactLocation(boardId,new NetId(fields[1]),position,strip.Kind);
                if(!board.Definition.TryGetHolePosition(location,out _,out _)) throw new ArgumentException("Seat row names a nonexistent hole.");
                if(!result.TryAdd(fields[0],location)) throw new ArgumentException("Duplicate package pin assignment.");
            }
            return result;
        }
        public static string Describe(LabProject project,ComponentInstanceId id)
        {
            var text=new StringBuilder("Actual retained-package breadboard seating\n");
            foreach(var seat in project.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==id))
                text.Append(seat.Pin).Append(" → ").Append(seat.Location).Append(" : ").AppendLine(Failure(project.Graph,project.Placements,project.Breadboards,project.PhysicalParts,seat)??"declared rigid endpoint alignment supported");
            text.AppendLine("This is a conservative rigid declared-geometry fit, not measured insertion force, socket compliance, lead-forming or manufacturer mechanical qualification. Finite contact and copper laws remain separate electrical branches.");
            return text.ToString();
        }
    }
}
