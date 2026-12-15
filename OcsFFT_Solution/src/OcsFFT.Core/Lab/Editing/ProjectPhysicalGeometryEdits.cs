using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class ProjectPhysicalTerminalGeometry
    {
        public PinId Pin { get; }
        public NetId Net { get; }
        public IsolatedPackagePoint Local { get; }
        public IsolatedPackagePoint World { get; }
        public ProjectPhysicalTerminalGeometry(PinId pin,NetId net,IsolatedPackagePoint local,IsolatedPackagePoint world)
        {
            Pin=pin;
            Net=net;
            Local=local;
            World=world;
        }
    }
    public static class ProjectPhysicalGeometryEdits
    {
        public static LabProject PrimitiveBody(LabProject project,ComponentInstanceId id,double length,double width,double height,string bodyMaterial,string leadMaterial,string attribution)
        {
            var part=project.PhysicalParts.Require(id);
            var c=part.Construction();
            if(!c.Primitive.HasValue) throw new ArgumentException("Package-backed families require complete canonical physical records; arbitrary envelope resizing cannot silently move only rendered pins.");
            if(string.IsNullOrWhiteSpace(attribution)||attribution.Length>1500) throw new ArgumentException("Explicit independent body/lead geometry attribution required.");
            var evidence=new Provenance(SourceKind.UserDefined,attribution);
            var replacement=new AssemblyComponent(c.Id,c.Primitive,c.Value,c.SeriesOhms,length,width,height,null,null,c.Drive,c.Environment,c.Pose,c.Terminals,bodyMaterial,leadMaterial,evidence);
            var next=ProjectPhysicalEdits.Replace(project,id,part.WithConstruction(replacement));
            PhysicalRetainedClearance.RequireClear(next,id,PhysicalRetainedMotion.Pose(next,id));
            foreach(var route in next.WireRoutes.Routes.Where(r=>r.StartPin.Owner==id||r.EndPin.Owner==id).ToArray())
                next.WireRoutes.Set(route.WithControlPoints(Array.Empty<WireRoutePoint>()));
            return ProjectPhysicalEdits.Copy(next);
        }
        public static IReadOnlyList<ProjectPhysicalTerminalGeometry> Terminals(LabProject project,ComponentInstanceId id)
        {
            var part=project.PhysicalParts.Require(id);
            var rows=new List<ProjectPhysicalTerminalGeometry>();
            foreach(var terminal in part.Pins)
            {
                var pin=PinId.Of(id,terminal);
                rows.Add(new ProjectPhysicalTerminalGeometry(pin,project.Graph.NetOf(pin),part.LocalEndpoint(terminal),ProjectPhysicalHarness.Endpoint(project,pin)));
            }
            return rows.AsReadOnly();
        }
        public static string Describe(LabProject project,ComponentInstanceId id)
        {
            var c=project.PhysicalParts.Require(id).Construction();
            if(!project.Placements.TryGet(id,out var pose)) throw new ArgumentException("Actual main physical placement required.");
            var text=new StringBuilder("Independent physical construction / endpoint ledger\n");
            text.Append("Actual main component: ").AppendLine(id.Value);
            text.Append("Family law: ").AppendLine(c.FamilyName);
            text.Append("Actual main pose (m/rad): ").Append(N(pose.X)).Append(", ").Append(N(pose.Y)).Append(", ").Append(N(pose.Z)).Append(", ").AppendLine(N(pose.RotationRadians));
            if(c.Primitive.HasValue)
            {
                text.Append("Primitive body dimensions (m): ").Append(N(c.Length)).Append(" × ").Append(N(c.Width)).Append(" × ").AppendLine(N(c.Height));
                text.Append("Body material: ").AppendLine(c.BodyMaterial);
                text.Append("Lead material: ").AppendLine(c.LeadMaterial);
                text.Append("Independent geometry evidence: ").AppendLine(c.BodyEvidence.Reference);
                text.AppendLine("The declared dimensions/materials do not manufacture a new electrical resistance, capacitance, inductance or power rating.");
            }
            else
            {
                text.AppendLine("The independent canonical package record supplies dimensions, lead anchors and exposed endpoints. Edit that complete package record rather than reshaping a generic box while leaving real pins behind.");
            }
            if(project.PhysicalParts.Require(id).Carrier!=null) text.AppendLine(project.PhysicalParts.Require(id).Carrier.PinMap());
            foreach(var pin in Terminals(project,id))
            {
                text.Append(pin.Pin).Append(" → ").Append(pin.Net.IsEmpty?"DISCONNECTED":pin.Net.Value).AppendLine();
                text.Append("  local (m) ").Append(N(pin.Local.X)).Append(", ").Append(N(pin.Local.Y)).Append(", ").AppendLine(N(pin.Local.Z));
                text.Append("  world (m) ").Append(N(pin.World.X)).Append(", ").Append(N(pin.World.Y)).Append(", ").AppendLine(N(pin.World.Z));
            }
            if(c.Instrumented?.Connector!=null) text.AppendLine("Connector endpoints above use the retained initial mating coordinate. Accepted moving-connector geometry must use the matching run endpoint; a pin ledger is not an accepted contact-state receipt.");
            text.AppendLine("Geometry review is not manufacturer CAD, insertion fit, creepage or mechanical/electrical safety qualification.");
            return text.ToString();
        }
        public static string Csv(LabProject project)
        {
            var text=new StringBuilder("actual_main_pin,actual_main_net,local_x_m,local_y_m,local_z_m,world_x_m,world_y_m,world_z_m\n");
            foreach(var id in project.PhysicalParts.Ids)
                foreach(var pin in Terminals(project,id))
                    text.Append(Q(pin.Pin.ToString())).Append(',').Append(Q(pin.Net.Value??"")).Append(',').Append(N(pin.Local.X)).Append(',').Append(N(pin.Local.Y)).Append(',').Append(N(pin.Local.Z)).Append(',')
                        .Append(N(pin.World.X)).Append(',').Append(N(pin.World.Y)).Append(',').Append(N(pin.World.Z)).AppendLine();
            return text.ToString();
        }
        public static LabProject PlaceOnPlane(LabProject project,IEnumerable<ComponentInstanceId> components,double planeZ,double clearance)
        {
            if(!double.IsFinite(planeZ)||!double.IsFinite(clearance)||Math.Abs(planeZ)>.4||clearance<0||clearance>.05) throw new ArgumentException("Explicit bounded plane height and nonnegative clearance required.");
            var ids=components?.ToArray()??throw new ArgumentNullException(nameof(components));
            if(ids.Length==0||ids.Distinct().Count()!=ids.Length) throw new ArgumentException("Nonempty distinct physical component selection required.");
            var next=ProjectPhysicalEdits.Copy(project);
            foreach(var id in ids)
            {
                var part=next.PhysicalParts.Require(id);
                if(next.BreadboardSeats.Seats.Any(s=>s.Pin.Owner==id)) throw new ArgumentException("A seated construction cannot be lifted or dropped as a free physical body.");
                if(!next.Placements.TryGet(id,out var p)) throw new ArgumentException("Selected physical part has no actual pose.");
                var envelope=ProjectPhysicalEnvelope.Create(part,p);
                double minimum=envelope.MinZ;
                foreach(var pin in Terminals(next,id)) minimum=Math.Min(minimum,pin.World.Z);
                double delta=planeZ+clearance-minimum;
                next.Placements.Set(id,new Placement(p.X,p.Y,p.Z+delta,p.RotationRadians));
            }
            foreach(var route in next.WireRoutes.Routes.Where(r=>ids.Contains(r.StartPin.Owner)||ids.Contains(r.EndPin.Owner)).ToArray())
                next.WireRoutes.Set(route.WithControlPoints(Array.Empty<WireRoutePoint>()));
            next.State=null;
            next.Scope?.Invalidate();
            next.DcSupply?.InvalidateReadbacks();
            return ProjectPhysicalEdits.Copy(next);
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
