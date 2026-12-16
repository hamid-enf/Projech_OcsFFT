using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Detached preparation evidence. This describes a proposal, not a live
    /// contact map, an accepted publication or a successful solver trajectory.
    /// </summary>
    public sealed class NativeInsertionEvidence
    {
        private readonly ReadOnlyCollection<BreadboardContactLocation> _contacts;
        private readonly Placement _placement;
        public ComponentInstanceId Owner { get; }
        public BoardId Board { get; }
        public Placement Placement => _placement;
        public IReadOnlyList<BreadboardContactLocation> Contacts => _contacts;
        public bool HasPlan { get; }
        public bool Ready { get; }
        public bool ShuntsComponent { get; }
        public bool ShuntApproved { get; }
        public string Detail { get; }
        public string Remedy { get; }
        public bool BodyReviewPerformed { get; }
        public NativeInsertionBodyPolicy BodyPolicy { get; }
        public bool KnownBodiesClear { get; }
        public bool BodyCoverageComplete { get; }
        public int CheckedRetainedOwners { get; }
        public int CheckedNativeOwners { get; }
        public int UnresolvedOwners { get; }
        public string BeforeFingerprint { get; }
        public string AfterFingerprint { get; }
        internal NativeInsertionEvidence(ComponentInstanceId owner,bool ready,bool shuntApproved,
            EditResult result,BreadboardInsertionPlan plan,MixedBodyClearance bodies,
            ProjectPublicationPlan publication,NativeInsertionBodyPolicy bodyPolicy)
        {
            if(result==null) throw new ArgumentNullException(nameof(result));
            if(ready&&publication==null)
                throw new ArgumentException("Ready insertion evidence requires frozen document endpoints.");
            if(ready&&(!result.Ok||plan==null))
                throw new ArgumentException("Ready insertion evidence requires successful preparation and a plan.");
            BodyPolicy=bodyPolicy;
            Owner=owner;
            Ready=ready;
            ShuntApproved=shuntApproved;
            Detail=result.Detail??"";
            Remedy=result.Remedy??"";
            HasPlan=plan!=null;
            Board=plan==null?default(BoardId):plan.Board;
            _placement=plan==null?default(Placement):plan.Placement;
            ShuntsComponent=plan!=null&&plan.ShuntsComponent;
            _contacts=Array.AsReadOnly(plan==null
                ?Array.Empty<BreadboardContactLocation>():plan.Contacts.ToArray());
            BodyReviewPerformed=bodies!=null;
            KnownBodiesClear=bodies!=null&&bodies.Clear;
            BodyCoverageComplete=bodies!=null&&bodies.Complete;
            CheckedRetainedOwners=bodies==null?0:bodies.CheckedRetainedOwners;
            CheckedNativeOwners=bodies==null?0:bodies.CheckedNativeOwners;
            UnresolvedOwners=bodies==null?0:bodies.Unresolved.Count;
            BeforeFingerprint=publication?.BeforeFingerprint??"";
            AfterFingerprint=publication?.AfterFingerprint??"";
        }
        public void RequireReady()
        {
            if(!Ready) throw new InvalidOperationException(Describe());
        }
        public void RequireCompleteBodyReview()
        {
            RequireReady();
            if(!BodyReviewPerformed)
                throw new InvalidOperationException("No mixed-body review was performed for this preparation.");
            if(!KnownBodiesClear)
                throw new InvalidOperationException("Known-body contact prevents complete-body permission.");
            if(!BodyCoverageComplete)
                throw new InvalidOperationException("Unresolved owner geometry prevents complete-body permission.");
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.Append("Native insertion evidence: ").AppendLine(Owner.Value);
            text.Append("Ready for external publication: ").AppendLine(Ready.ToString());
            text.Append("Plan available: ").AppendLine(HasPlan.ToString());
            text.Append("Preparation: ").AppendLine(Detail);
            if(Remedy.Length!=0) text.Append("Remedy: ").AppendLine(Remedy);
            if(HasPlan)
            {
                text.Append("Destination board: ").AppendLine(Board.Value);
                text.Append("Planned contacts: ").AppendLine(_contacts.Count.ToString(CultureInfo.InvariantCulture));
                text.Append("Shunts component: ").AppendLine(ShuntsComponent.ToString());
                text.Append("Explicit shunt permission: ").AppendLine(ShuntApproved.ToString());
            }
            text.Append("Body policy: ").AppendLine(BodyPolicy.ToString());
            text.Append("Body review performed: ").AppendLine(BodyReviewPerformed.ToString());
            if(BodyReviewPerformed)
            {
                text.Append("Known bodies clear: ").AppendLine(KnownBodiesClear.ToString());
                text.Append("Coverage complete: ").AppendLine(BodyCoverageComplete.ToString());
                text.Append("Unresolved owners: ").AppendLine(UnresolvedOwners.ToString(CultureInfo.InvariantCulture));
            }
            if(Ready)
            {
                text.Append("Before SHA256: ").AppendLine(BeforeFingerprint);
                text.Append("After SHA256: ").AppendLine(AfterFingerprint);
            }
            text.Append("Preparation evidence only; authoritative readback, renderer and solver acceptance remain separate.");
            return text.ToString();
        }
    }
}
