using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalHoleOccupant
    {
        public string Kind { get; }
        public string Identity { get; }
        public string Terminal { get; }
        public BreadboardContactLocation Location { get; }
        public string GeometryFailure { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        internal PhysicalHoleOccupant(LabProject project,string kind,string identity,string terminal,BreadboardContactLocation location,string failure=null)
        {
            Kind=kind;
            Identity=identity;
            Terminal=terminal;
            Location=location;
            if(!project.Breadboards.TryGet(location.BoardId,out var board)||!board.Definition.TryGetHolePosition(location,out double x,out double y))
                throw new ArgumentException("Actual retained occupant references a missing physical aperture: "+identity+" / "+terminal);
            board.LocalToWorld(x,y,0,out double wx,out double wy,out double wz);
            X=wx;
            Y=wy;
            Z=wz;
            GeometryFailure=failure;
        }
    }
    public sealed class PhysicalHoleConflict
    {
        public BreadboardContactLocation Location { get; }
        public IReadOnlyList<PhysicalHoleOccupant> Occupants { get; }
        internal PhysicalHoleConflict(BreadboardContactLocation location,IEnumerable<PhysicalHoleOccupant> occupants)
        {
            Location=location;
            Occupants=Array.AsReadOnly(occupants.ToArray());
            if(Occupants.Count<2) throw new ArgumentException("A physical conflict requires two or more independent occupied tips/leads.");
        }
    }
    public sealed class ProjectPhysicalContactInventory
    {
        public IReadOnlyList<PhysicalHoleOccupant> Occupants { get; }
        public IReadOnlyList<PhysicalHoleConflict> Conflicts { get; }
        public int HoleCount { get; }
        public int OccupiedHoleCount { get; }
        public int UnseatedRetainedLeads { get; }
        public int InvalidLeadGeometry { get; }
        private ProjectPhysicalContactInventory(LabProject project)
        {
            var occupants=new List<PhysicalHoleOccupant>();
            foreach(var seat in project.BreadboardSeats.Seats)
            {
                bool retained=project.PhysicalParts.Ids.Contains(seat.Pin.Owner);
                string failure=retained?ProjectPhysicalSeating.Failure(project.Graph,project.Placements,project.Breadboards,project.PhysicalParts,seat):null;
                occupants.Add(new PhysicalHoleOccupant(project,retained?"retained-package-lead":"legacy-package-lead",seat.Pin.Owner.Value,seat.Pin.PinName,seat.Location,failure));
            }
            foreach(var jumper in project.Breadboards.Jumpers)
            {
                occupants.Add(new PhysicalHoleOccupant(project,"jumper",jumper.Id,"start",jumper.Start));
                occupants.Add(new PhysicalHoleOccupant(project,"jumper",jumper.Id,"end",jumper.End));
            }
            foreach(var channel in project.DcSupply.Channels)
            {
                Add("supply",channel.Number,"positive",channel.Positive);
                Add("supply",channel.Number,"negative",channel.Negative);
            }
            foreach(var channel in project.Generator.Channels)
            {
                Add("generator",channel.Number,"positive",channel.Positive);
                Add("generator",channel.Number,"negative",channel.Negative);
            }
            foreach(var channel in project.Scope.Channels)
            {
                Add("scope",channel.Number,"tip",channel.Tip);
                Add("scope",channel.Number,"return",channel.Ground);
            }
            void Add(string kind,int channel,string terminal,BreadboardContactLocation? location)
            {
                if(location.HasValue) occupants.Add(new PhysicalHoleOccupant(project,kind,channel.ToString(CultureInfo.InvariantCulture),terminal,location.Value));
            }
            Occupants=Array.AsReadOnly(occupants.OrderBy(o=>o.Location.BoardId.Value,StringComparer.Ordinal).ThenBy(o=>o.Location.StripId.Value,StringComparer.Ordinal).ThenBy(o=>o.Location.Position).ToArray());
            var grouped=occupants.GroupBy(o=>o.Location).ToArray();
            Conflicts=Array.AsReadOnly(grouped.Where(g=>g.Count()>1).Select(g=>new PhysicalHoleConflict(g.Key,g)).ToArray());
            OccupiedHoleCount=grouped.Length;
            HoleCount=project.Breadboards.Boards.Sum(b=>b.Definition.Strips.Sum(s=>s.Count));
            var seated=new HashSet<PinId>(project.BreadboardSeats.Seats.Select(s=>s.Pin));
            UnseatedRetainedLeads=project.PhysicalParts.Ids.Sum(id=>project.PhysicalParts.Require(id).Pins.Count(pin=>!seated.Contains(PinId.Of(id,pin))));
            InvalidLeadGeometry=occupants.Count(o=>o.GeometryFailure!=null);
        }
        public static ProjectPhysicalContactInventory Inspect(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            return new ProjectPhysicalContactInventory(project);
        }
        public IEnumerable<PhysicalHoleOccupant> At(BreadboardContactLocation location)
        {
            return Occupants.Where(o=>o.Location.Equals(location));
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("Actual physical aperture inventory; no electrical node merging is performed by this review.");
            text.Append(HoleCount).Append(" actual apertures; ").Append(OccupiedHoleCount).Append(" occupied apertures; ").Append(Occupants.Count).AppendLine(" actual leads/tips");
            text.Append(Conflicts.Count).Append(" multiply occupied holes; ").Append(InvalidLeadGeometry).Append(" invalid actual retained lead geometries; ").Append(UnseatedRetainedLeads).AppendLine(" unseated retained leads");
            text.AppendLine("Unseated leads are not automatically errors: loose packages can be wired by an explicit main net. A seated physical contact is never inferred from graphical overlap. Same copper-strip membership does not permit two leads in the same aperture.");
            foreach(var conflict in Conflicts)
            {
                text.Append("CONFLICT ").AppendLine(conflict.Location.ToString());
                foreach(var occupant in conflict.Occupants)
                    text.Append("  ").Append(occupant.Kind).Append('/').Append(occupant.Identity).Append('/').AppendLine(occupant.Terminal);
            }
            foreach(var occupant in Occupants.Where(o=>o.GeometryFailure!=null))
                text.Append("GEOMETRY ").Append(occupant.Identity).Append('/').Append(occupant.Terminal).Append(": ").AppendLine(occupant.GeometryFailure);
            foreach(var group in Occupants.GroupBy(o=>o.Location.BoardId))
            {
                text.Append("BOARD ").AppendLine(group.Key.Value);
                foreach(var occupant in group)
                    text.Append("  ").Append(occupant.Location.StripId.Value).Append('[').Append(occupant.Location.Position).Append("] ").Append(occupant.Kind).Append('/').Append(occupant.Identity).Append('/').Append(occupant.Terminal).Append(" @ ")
                        .Append(N(occupant.X)).Append(',').Append(N(occupant.Y)).Append(',').Append(N(occupant.Z)).AppendLine(" m");
            }
            return text.ToString();
        }
        public void WriteCsv(TextWriter writer)
        {
            if(writer==null) throw new ArgumentNullException(nameof(writer));
            writer.WriteLine("kind,identity,terminal,board,strip,position,world_x_m,world_y_m,world_surface_z_m,occupancy_count,geometry_failure");
            foreach(var occupant in Occupants)
                writer.WriteLine(string.Join(",",Q(occupant.Kind),Q(occupant.Identity),Q(occupant.Terminal),Q(occupant.Location.BoardId.Value),Q(occupant.Location.StripId.Value),occupant.Location.Position.ToString(CultureInfo.InvariantCulture),N(occupant.X),N(occupant.Y),N(occupant.Z),At(occupant.Location).Count().ToString(CultureInfo.InvariantCulture),Q(occupant.GeometryFailure??"")));
        }
        public static string PinPattern(LabProject project,ComponentInstanceId id)
        {
            var part=project.PhysicalParts.Require(id);
            var text=new StringBuilder("actual_pin,local_endpoint_x_m,local_endpoint_y_m,local_endpoint_z_m,world_endpoint_x_m,world_endpoint_y_m,world_endpoint_z_m,persisted_hole\n");
            if(!project.Placements.TryGet(id,out var pose)) throw new ArgumentException("Actual retained part has no persisted physical pose.");
            double co=Math.Cos(pose.RotationRadians),si=Math.Sin(pose.RotationRadians);
            foreach(string pin in part.Pins)
            {
                var point=part.LocalEndpoint(pin);
                var seat=project.BreadboardSeats.Seats.SingleOrDefault(s=>s.Pin==PinId.Of(id,pin));
                text.Append(Q(pin)).Append(',').Append(N(point.X)).Append(',').Append(N(point.Y)).Append(',').Append(N(point.Z)).Append(',')
                    .Append(N(pose.X+co*point.X-si*point.Y)).Append(',').Append(N(pose.Y+si*point.X+co*point.Y)).Append(',').Append(N(pose.Z+point.Z)).Append(',')
                    .Append(Q(seat==null?"":seat.Location.ToString())).AppendLine();
            }
            return text.ToString();
        }
        public static string BoardCoordinates(LabProject project,BoardId id)
        {
            if(!project.Breadboards.TryGet(id,out var board)) throw new ArgumentException("Existing actual board required.");
            var text=new StringBuilder("board,strip,position,kind,local_x_m,local_y_m,world_x_m,world_y_m,world_surface_z_m\n");
            foreach(var strip in board.Definition.Strips)
                for(int position=0;position<strip.Count;position++)
                {
                    strip.GetHolePosition(position,out double x,out double y);
                    board.LocalToWorld(x,y,0,out double wx,out double wy,out double wz);
                    text.Append(Q(id.Value)).Append(',').Append(Q(strip.Id)).Append(',').Append(position.ToString(CultureInfo.InvariantCulture)).Append(',').Append(strip.Kind).Append(',')
                        .Append(N(x)).Append(',').Append(N(y)).Append(',').Append(N(wx)).Append(',').Append(N(wy)).Append(',').Append(N(wz)).AppendLine();
                }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
