using System;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum PhysicalBodyPlacementPolicy
    {
        OrientedKnownBodies,
        RequireCompleteBodyInventory,
        ConservativeRetainedBounds
    }
    /// <summary>
    /// Names the exact interaction policy. A successful edit permission is not a
    /// safety certificate or proof that conductors and equipment do not collide.
    /// </summary>
    public sealed class PhysicalPlacementReview
    {
        public ComponentInstanceId Owner { get; }
        public Placement Proposal { get; }
        public PhysicalBodyPlacementPolicy Policy { get; }
        public MixedBodyClearance Oriented { get; }
        public PhysicalRetainedClearance BroadBounds { get; }
        public bool KnownBodyConflict => !Oriented.Clear;
        public bool MissingBodyCoverage => !Oriented.Complete;
        public bool BroadBoundsOnlyRefusal => Oriented.Clear&&!BroadBounds.Clear;
        public bool Allowed => Oriented.Clear&&
            (Policy!=PhysicalBodyPlacementPolicy.RequireCompleteBodyInventory||Oriented.Complete)&&
            (Policy!=PhysicalBodyPlacementPolicy.ConservativeRetainedBounds||BroadBounds.Clear);
        public string Decision
        {
            get
            {
                if(KnownBodyConflict) return "Refused: known oriented body contact.";
                if(Policy==PhysicalBodyPlacementPolicy.RequireCompleteBodyInventory&&MissingBodyCoverage)
                    return "Refused: body inventory contains unresolved native geometry.";
                if(Policy==PhysicalBodyPlacementPolicy.ConservativeRetainedBounds&&!BroadBounds.Clear)
                    return "Refused by conservative retained reporting bounds, not by oriented solid contact.";
                return MissingBodyCoverage
                    ?"Allowed by known-body interaction policy; full body coverage remains incomplete."
                    :"Allowed within the declared body-only interaction policy.";
            }
        }
        private PhysicalPlacementReview(LabProject project,ComponentInstanceId owner,Placement pose,
            PhysicalBodyPlacementPolicy policy,double margin)
        {
            if(!Enum.IsDefined(typeof(PhysicalBodyPlacementPolicy),policy))
                throw new ArgumentException("Explicit supported physical body placement policy required.");
            if(project==null) throw new ArgumentNullException(nameof(project));
            project.PhysicalParts.Require(owner).Validate(project.Graph.Component(owner));
            Owner=owner;
            Proposal=PhysicalMountGeometry.RequirePose(pose);
            Policy=policy;
            Oriented=MixedBodyClearance.Inspect(project,owner,pose,margin);
            BroadBounds=PhysicalRetainedClearance.Inspect(project,owner,pose,margin);
        }
        public static PhysicalPlacementReview Inspect(LabProject project,ComponentInstanceId owner,
            Placement pose,PhysicalBodyPlacementPolicy policy=PhysicalBodyPlacementPolicy.OrientedKnownBodies,
            double margin=0)
        {
            return new PhysicalPlacementReview(project,owner,pose,policy,margin);
        }
        public void RequireAllowed()
        {
            if(!Allowed)
            {
                string owners=KnownBodyConflict
                    ?string.Join(", ",Oriented.Conflicts.Select(c=>c.Owner.Value))
                    :MissingBodyCoverage&&Policy==PhysicalBodyPlacementPolicy.RequireCompleteBodyInventory
                        ?string.Join(", ",Oriented.Unresolved.Select(c=>c.Owner.Value))
                        :string.Join(", ",BroadBounds.Conflicts.Select(c=>c.Owner.Value));
                throw new ArgumentException(Decision+" Owners: "+owners);
            }
        }
        public string Describe()
        {
            var text=new StringBuilder("Physical placement interaction decision\n");
            text.Append("Owner: ").AppendLine(Owner.Value);
            text.Append("Policy: ").AppendLine(Policy.ToString());
            text.AppendLine(Decision);
            text.Append("Broad-bounds-only candidate conflict: ").AppendLine(BroadBoundsOnlyRefusal?"yes":"no");
            text.AppendLine("Oriented known-body policy does not fill the air between a lifted original device and its separate carrier PCB. ConservativeRetainedBounds can deliberately refuse that broad-envelope overlap; the two policies are never silently combined.");
            text.AppendLine(Oriented.Describe());
            text.AppendLine("Leads, header conductors, fanout, cable paths, equipment, insertion force, insulation and safety remain outside this interaction permission.");
            return text.ToString();
        }
    }
}
