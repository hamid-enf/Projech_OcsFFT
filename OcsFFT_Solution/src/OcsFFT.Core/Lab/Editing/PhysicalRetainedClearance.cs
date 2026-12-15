using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class PhysicalRetainedBodyConflict
    {
        public ComponentInstanceId Owner { get; }
        public ProjectPhysicalEnvelope Envelope { get; }
        public double Separation { get; }
        internal PhysicalRetainedBodyConflict(ComponentInstanceId owner,ProjectPhysicalEnvelope envelope,double separation)
        {
            Owner=owner;
            Envelope=envelope;
            Separation=separation;
        }
    }
    /// <summary>Conservative retained body/actuator clearance, never lead or CAD certification.</summary>
    public sealed class PhysicalRetainedClearance
    {
        public IReadOnlyList<PhysicalRetainedBodyConflict> Conflicts { get; }
        public IReadOnlyList<ComponentInstanceId> UnreviewedNativeOwners { get; }
        public ProjectPhysicalEnvelope Candidate { get; }
        public double Margin { get; }
        public bool Clear => Conflicts.Count==0;
        private PhysicalRetainedClearance(LabProject project,ComponentInstanceId owner,Placement pose,double margin)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            if(!double.IsFinite(margin)||margin<0||margin>.02)
                throw new ArgumentException("Explicit retained body clearance margin must be 0..20 mm.");
            Margin=margin;
            var part=project.PhysicalParts.Require(owner);
            PhysicalMountGeometry.RequireWorkspace(part,pose);
            Candidate=ProjectPhysicalEnvelope.Create(part,pose);
            var conflicts=new List<PhysicalRetainedBodyConflict>();
            foreach(var other in project.PhysicalParts.Ids.OrderBy(id=>id.Value,StringComparer.Ordinal))
            {
                if(other==owner) continue;
                if(!project.Placements.TryGet(other,out var otherPose))
                    throw new ArgumentException("Cannot review clearance for an unplaced retained body: "+other);
                var box=ProjectPhysicalEnvelope.Create(project.PhysicalParts.Require(other),otherPose);
                if(Candidate.Intersects(box,margin))
                    conflicts.Add(new PhysicalRetainedBodyConflict(other,box,Candidate.Separation(box)));
            }
            Conflicts=conflicts.AsReadOnly();
            UnreviewedNativeOwners=Array.AsReadOnly(project.Graph.Components
                .Where(c=>!project.PhysicalParts.TryGet(c.Id,out _))
                .Select(c=>c.Id).OrderBy(id=>id.Value,StringComparer.Ordinal).ToArray());
        }
        public static PhysicalRetainedClearance Inspect(LabProject project,ComponentInstanceId owner,
            Placement pose,double margin=0)
        {
            return new PhysicalRetainedClearance(project,owner,pose,margin);
        }
        public static void RequireClear(LabProject project,ComponentInstanceId owner,Placement pose,double margin=0)
        {
            MixedBodyClearance.Inspect(project,owner,pose,margin).RequireKnownClear();
            var review=Inspect(project,owner,pose,margin);
            if(!review.Clear)
                throw new ArgumentException("Requested package/carrier body overlaps retained component(s): "+
                    string.Join(", ",review.Conflicts.Select(c=>c.Owner.Value)));
        }
        public string Describe()
        {
            var text=new StringBuilder("Retained package/carrier clearance\n");
            text.AppendLine("Conservative transformed body/actuator AABBs. Named lead tips are checked separately. This is not manufacturer CAD, creepage, electrical safety or insertion-force qualification.");
            text.Append("Margin (m): ").AppendLine(Margin.ToString("G17",CultureInfo.InvariantCulture));
            text.Append("Retained body conflicts: ").AppendLine(Conflicts.Count.ToString(CultureInfo.InvariantCulture));
            foreach(var conflict in Conflicts)
                text.Append("Conflict with ").Append(conflict.Owner).Append("; AABB separation (m): ")
                    .AppendLine(conflict.Separation.ToString("G17",CultureInfo.InvariantCulture));
            text.Append("Native package owners outside this check: ")
                .AppendLine(UnreviewedNativeOwners.Count.ToString(CultureInfo.InvariantCulture));
            foreach(var owner in UnreviewedNativeOwners)
                text.Append("Unreviewed native body: ").AppendLine(owner.Value);
            if(Clear)
                text.AppendLine("No retained-body conflict found; unreviewed native bodies, equipment and conductors can still collide.");
            return text.ToString();
        }
    }
}
