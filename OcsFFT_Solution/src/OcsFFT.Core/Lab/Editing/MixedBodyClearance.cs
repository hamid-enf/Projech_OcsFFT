using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class MixedBodyConflict
    {
        public ComponentInstanceId Owner { get; }
        public bool IsRetained { get; }
        public PhysicalBodySet Bodies { get; }
        public IReadOnlyList<BodyBoxContact> Contacts { get; }
        internal MixedBodyConflict(ComponentInstanceId owner,bool retained,PhysicalBodySet bodies,
            IReadOnlyList<BodyBoxContact> contacts)
        {
            Owner=owner;
            IsRetained=retained;
            Bodies=bodies;
            Contacts=contacts;
        }
    }
    /// <summary>Known body collision and coverage completeness are independent results.</summary>
    public sealed class MixedBodyClearance
    {
        public ComponentInstanceId Owner { get; }
        public PhysicalBodySet Candidate { get; }
        public IReadOnlyList<MixedBodyConflict> Conflicts { get; }
        public IReadOnlyList<NativeBodyBounds> Unresolved { get; }
        public int CheckedRetainedOwners { get; }
        public int CheckedNativeOwners { get; }
        public int IgnoredMarkers { get; }
        public bool Clear => Conflicts.Count==0;
        public bool Complete => Unresolved.Count==0;
        public double Margin { get; }
        private MixedBodyClearance(LabProject project,ComponentInstanceId owner,Placement pose,double margin)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            if(!double.IsFinite(margin)||margin<0||margin>.02)
                throw new ArgumentException("Mixed body margin must be a finite 0..20 mm.");
            Owner=owner;
            Margin=margin;
            if(project.PhysicalParts.TryGet(owner,out var part))
            {
                part.Validate(project.Graph.Component(owner));
                Candidate=PhysicalBodySet.Retained(part,pose);
            }
            else
            {
                var native=NativeBodyBounds.Inspect(project,owner,pose);
                if(native.Coverage!=NativeBodyCoverage.DeclaredFootprint)
                    throw new ArgumentException("Candidate has no supported solid body reserve: "+native.Reason);
                Candidate=native.Bodies;
            }
            var conflicts=new List<MixedBodyConflict>();
            var unresolved=new List<NativeBodyBounds>();
            foreach(var component in project.Graph.Components.OrderBy(c=>c.Id.Value,StringComparer.Ordinal))
            {
                if(component.Id==owner) continue;
                PhysicalBodySet bodies;
                bool retained=project.PhysicalParts.TryGet(component.Id,out var other);
                if(retained)
                {
                    other.Validate(component);
                    if(!project.Placements.TryGet(component.Id,out var otherPose))
                        throw new ArgumentException("Retained obstacle lacks an actual placement: "+component.Id);
                    bodies=PhysicalBodySet.Retained(other,otherPose);
                    CheckedRetainedOwners++;
                }
                else
                {
                    var native=NativeBodyBounds.Inspect(project,component.Id);
                    if(native.Coverage==NativeBodyCoverage.NonPhysicalMarker)
                    {
                        IgnoredMarkers++;
                        continue;
                    }
                    if(native.Coverage==NativeBodyCoverage.Unresolved)
                    {
                        unresolved.Add(native);
                        continue;
                    }
                    bodies=native.Bodies;
                    CheckedNativeOwners++;
                }
                var contacts=Candidate.Contacts(bodies,margin);
                if(contacts.Count!=0)
                    conflicts.Add(new MixedBodyConflict(component.Id,retained,bodies,contacts));
            }
            Conflicts=conflicts.AsReadOnly();
            Unresolved=unresolved.AsReadOnly();
        }
        public static MixedBodyClearance Inspect(LabProject project,ComponentInstanceId owner,
            Placement pose,double margin=0)
        {
            return new MixedBodyClearance(project,owner,pose,margin);
        }
        public void RequireKnownClear()
        {
            if(!Clear)
                throw new ArgumentException("Declared package bodies overlap: "+string.Join(", ",Conflicts.Select(c=>c.Owner.Value)));
        }
        public void RequireCompleteClear()
        {
            RequireKnownClear();
            if(!Complete)
                throw new ArgumentException("Mixed-scene body review is incomplete: "+
                    string.Join(", ",Unresolved.Select(r=>r.Owner.Value+" — "+r.Reason)));
        }
        public string Describe()
        {
            var text=new StringBuilder("Mixed package body clearance\n");
            text.AppendLine("Broad AABBs are reporting bounds; oriented body prisms decide known conflicts. Original-device and breakout-board solids are separate. Lead conductors and electrical contacts are checked separately.");
            text.Append("Checked retained owners: ").AppendLine(CheckedRetainedOwners.ToString(CultureInfo.InvariantCulture));
            text.Append("Checked native footprint reserves: ").AppendLine(CheckedNativeOwners.ToString(CultureInfo.InvariantCulture));
            text.Append("Known owner conflicts: ").AppendLine(Conflicts.Count.ToString(CultureInfo.InvariantCulture));
            text.Append("Unresolved native owners: ").AppendLine(Unresolved.Count.ToString(CultureInfo.InvariantCulture));
            text.Append("Ignored datum markers: ").AppendLine(IgnoredMarkers.ToString(CultureInfo.InvariantCulture));
            foreach(var conflict in Conflicts)
            {
                text.Append(conflict.IsRetained?"Retained conflict: ":"Native reserve conflict: ").AppendLine(conflict.Owner.Value);
                foreach(var pair in conflict.Contacts)
                    text.Append("  ").Append(pair.FirstRole).Append(" / ").AppendLine(pair.SecondRole);
            }
            foreach(var row in Unresolved)
                text.Append("Unresolved native body: ").Append(row.Owner).Append(" — ").AppendLine(row.Reason);
            if(Clear&&!Complete)
                text.AppendLine("No known conflict is NOT a complete-scene pass: unreviewed native bodies, equipment and conductors can still collide.");
            text.AppendLine("Conservative declared-body interaction check; not manufacturer CAD, mesh intersection, creepage, insulation or mechanical safety qualification.");
            return text.ToString();
        }
    }
}
