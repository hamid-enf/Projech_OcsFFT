using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class PhysicalTranslationContact
    {
        public ComponentInstanceId Obstacle { get; }
        public PlanarBodySweep Sweep { get; }
        internal PhysicalTranslationContact(ComponentInstanceId obstacle,PlanarBodySweep sweep)
        {
            Obstacle=obstacle;
            Sweep=sweep;
        }
    }
    /// <summary>
    /// Optional continuous-body path diagnostic. A pointer drag is not evidence
    /// of an actual robot trajectory; endpoint seating remains a separate edit.
    /// </summary>
    public sealed class PhysicalTranslationReview
    {
        public ComponentInstanceId Owner { get; }
        public Placement Start { get; }
        public Placement Finish { get; }
        public IReadOnlyList<PhysicalTranslationContact> Contacts { get; }
        public IReadOnlyList<SceneBodyRow> Unresolved { get; }
        public int CheckedOwners { get; }
        public bool Clear => Contacts.Count==0;
        public bool Complete { get; }
        public double Margin { get; }
        private PhysicalTranslationReview(LabProject project,ComponentInstanceId owner,
            Placement finish,int ownerBudget,double margin)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            Owner=owner;
            Start=PhysicalRetainedMotion.Pose(project,owner);
            Finish=PhysicalMountGeometry.RequirePose(finish);
            if(Math.Abs(PhysicalMountGeometry.AngleDifference(Start.RotationRadians,Finish.RotationRadians))>1e-12)
                throw new ArgumentException("Translation review cannot certify a path that rotates the original package.");
            var part=project.PhysicalParts.Require(owner);
            PhysicalMountGeometry.RequireWorkspace(part,Finish);
            var start=PhysicalBodySet.Retained(part,Start);
            var end=PhysicalBodySet.Retained(part,Finish);
            // Pair testing is done below per moving solid; this inventory only
            // classifies owner coverage. Its pair budget cannot be mistaken for
            // completeness of this different moving-owner review.
            var inventory=PhysicalSceneBodyReview.Inspect(project,ownerBudget,1,margin);
            Margin=margin;
            var contacts=new List<PhysicalTranslationContact>();
            var unresolved=new List<SceneBodyRow>();
            bool candidateInventoried=false;
            foreach(var row in inventory.Rows)
            {
                if(row.Owner==owner)
                {
                    candidateInventoried=true;
                    continue;
                }
                if(row.Disposition==SceneBodyDisposition.Unresolved)
                {
                    unresolved.Add(row);
                    continue;
                }
                if(row.Bodies==null) continue;
                CheckedOwners++;
                for(int index=0;index<start.Boxes.Count;index++)
                    foreach(var obstacle in row.Bodies.Boxes)
                    {
                        var sweep=PlanarBodySweep.Inspect(start.Boxes[index],end.Boxes[index],obstacle,margin);
                        if(sweep.Intersects)
                            contacts.Add(new PhysicalTranslationContact(row.Owner,sweep));
                    }
            }
            Contacts=Array.AsReadOnly(contacts.OrderBy(c=>c.Sweep.EntryFraction.Value)
                .ThenBy(c=>c.Obstacle.Value,StringComparer.Ordinal)
                .ThenBy(c=>c.Sweep.MovingRole,StringComparer.Ordinal)
                .ThenBy(c=>c.Sweep.ObstacleRole,StringComparer.Ordinal).ToArray());
            Unresolved=unresolved.AsReadOnly();
            Complete=inventory.OmittedOwners==0&&candidateInventoried&&unresolved.Count==0;
        }
        public static PhysicalTranslationReview Inspect(LabProject project,ComponentInstanceId owner,
            Placement finish,int ownerBudget=PhysicalSceneBodyReview.DefaultOwnerBudget,double margin=0)
        {
            return new PhysicalTranslationReview(project,owner,finish,ownerBudget,margin);
        }
        public void RequireCompleteClear()
        {
            if(!Complete)
                throw new ArgumentException("Continuous translation owner inventory is incomplete. No path clearance pass is available.");
            if(!Clear)
                throw new ArgumentException("Continuous original-body/PCB translation collides with owner(s): "+
                    string.Join(", ",Contacts.Select(c=>c.Obstacle.Value).Distinct(StringComparer.Ordinal)));
        }
        public string Describe()
        {
            var text=new StringBuilder("Retained continuous translation body review\n");
            text.Append("Owner: ").AppendLine(Owner.Value);
            text.Append("Complete body inventory: ").AppendLine(Complete?"yes":"no");
            text.Append("Checked obstacle owners: ").AppendLine(CheckedOwners.ToString(System.Globalization.CultureInfo.InvariantCulture));
            text.Append("Known colliding solid paths: ").AppendLine(Contacts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach(var contact in Contacts)
                text.Append(contact.Obstacle.Value).Append(" — ").AppendLine(contact.Sweep.Describe());
            foreach(var row in Unresolved)
                text.Append("Unresolved owner: ").Append(row.Owner.Value).Append(" — ").AppendLine(row.Detail);
            text.AppendLine("Optional fixed-orientation linear path diagnostic only. Does not commit a gesture, change contacts or treat the pointer trace as a measured insertion trajectory. No lead flexibility, equipment, rotation or safety qualification.");
            return text.ToString();
        }
    }
}
