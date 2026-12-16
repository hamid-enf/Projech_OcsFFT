using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum ProjectRecoveryChoice
    {
        KeepWorkspace,
        UseProposal,
        UseComparisonBaseline
    }
    /// <summary>In-process one-attempt consent, not a signature or serialized credential.</summary>
    public sealed class ProjectRecoveryApproval
    {
        internal ProjectDocumentRecovery Owner { get; }
        public string WorkspaceFingerprint { get; }
        public string TargetFingerprint { get; }
        public bool Consumed { get; private set; }
        public string PolicyDescription { get; }
        internal ProjectRecoveryApproval(ProjectDocumentRecovery owner,ProjectRecoveryPolicy policy)
        {
            Owner=owner;
            PolicyDescription=policy.Describe();
            WorkspaceFingerprint=owner.BeforeFingerprint;
            TargetFingerprint=owner.TargetFingerprint;
        }
        internal void Consume(ProjectDocumentRecovery owner)
        {
            if(!ReferenceEquals(Owner,owner))
                throw new InvalidOperationException("Recovery approval belongs to a different draft.");
            if(Consumed) throw new InvalidOperationException("Recovery approval has already been used for a publication attempt.");
            Consumed=true;
        }
    }
    public sealed class ProjectRecoveryResult
    {
        public ProjectPublicationReceipt Receipt { get; }
        public ProjectPublicationJournal Journal { get; }
        public bool Accepted => Receipt.Accepted;
        public bool RequiresAuthoritativeRecovery => Receipt.Outcome==ProjectPublicationOutcome.RecoveryFailed;
        public bool WorkspaceAlignmentUnverified { get; }
        internal ProjectRecoveryResult(ProjectPublicationReceipt receipt,ProjectPublicationJournal journal)
        {
            Receipt=receipt??throw new ArgumentNullException(nameof(receipt));
            Journal=receipt.Accepted?journal:null;
            WorkspaceAlignmentUnverified=!receipt.Accepted&&journal.RequiresReset;
        }
    }
    /// <summary>
    /// Explicit whole-document recovery. No section blending or automatic rebase
    /// is offered: topology, construction, seating and instruments are coupled.
    /// A fresh one-entry journal makes the replaced current document undoable.
    /// Existing history is never modified by preparing or attempting recovery.
    /// </summary>
    public sealed class ProjectDocumentRecovery
    {
        private readonly ProjectPublicationPlan _plan;
        private readonly ReadOnlyCollection<string> _losses;
        private bool _publishing;
        public ProjectRecoveryChoice Choice { get; }
        public ProjectDocumentConflictReview Review { get; }
        public ProjectDocumentChangeInventory Changes { get; }
        public IReadOnlyList<string> WorkspaceEditsReplaced => _losses;
        public string BeforeFingerprint => _plan.BeforeFingerprint;
        public string TargetFingerprint => _plan.AfterFingerprint;
        public bool ChangesDocument => _plan.ChangesDocument;
        public bool IsPublishing => _publishing;
        private ProjectDocumentRecovery(ProjectDocumentConflictReview review,ProjectRecoveryChoice choice)
        {
            if(review==null) throw new ArgumentNullException(nameof(review));
            if(!Enum.IsDefined(typeof(ProjectRecoveryChoice),choice))
                throw new ArgumentException("Supported explicit recovery choice required.");
            Review=review;
            Choice=choice;
            var target=choice==ProjectRecoveryChoice.KeepWorkspace?review.Workspace():
                choice==ProjectRecoveryChoice.UseProposal?review.Proposal():review.Baseline();
            string label=choice==ProjectRecoveryChoice.KeepWorkspace?"Keep current workspace":
                choice==ProjectRecoveryChoice.UseProposal?"Recover proposed document":"Recover comparison baseline";
            _plan=new ProjectPublicationPlan(label,review.Workspace(),target);
            Changes=_plan.InspectChanges();
            var lossReview=ProjectDocumentConflictReview.Inspect(review.Baseline(),target,review.Workspace());
            _losses=Array.AsReadOnly(lossReview.OverwrittenWorkspaceSections.ToArray());
        }
        public static ProjectDocumentRecovery Prepare(ProjectDocumentConflictReview review,ProjectRecoveryChoice choice)
        {
            return new ProjectDocumentRecovery(review,choice);
        }
        public LabProject Before() => _plan.Before();
        public LabProject Target() => _plan.After();
        public bool MatchesBefore(LabProject current) => _plan.MatchesBefore(current);
        public ProjectRecoveryApproval Approve(LabProject authoritative,IEnumerable<string> acknowledgedReplacementSections,ProjectRecoveryPolicy policy=null)
        {
            if(_publishing) throw new InvalidOperationException("Cannot approve recovery while an attempt is publishing.");
            Review.RequireWorkspace(authoritative);
            policy=policy??ProjectRecoveryPolicy.WholeDocument;
            policy.RequireAllowed(this);
            if(acknowledgedReplacementSections==null)
                throw new ArgumentNullException(nameof(acknowledgedReplacementSections));
            var acknowledged=new HashSet<string>(StringComparer.Ordinal);
            int count=0;
            foreach(string section in acknowledgedReplacementSections)
            {
                if(++count>64) throw new ArgumentException("Recovery consent section budget exceeded.");
                if(string.IsNullOrWhiteSpace(section)||section.Length>160)
                    throw new ArgumentException("Explicit bounded recovery consent section names required.");
                if(!acknowledged.Add(section))
                    throw new ArgumentException("Duplicate recovery consent section: "+section);
            }
            if(!acknowledged.SetEquals(_losses))
                throw new ArgumentException("Recovery consent must name exactly the workspace-edited sections being replaced: "+string.Join(", ",_losses));
            // A caller-supplied consent enumerator may execute arbitrary code.
            // Recheck after enumeration rather than granting stale consent.
            Review.RequireWorkspace(authoritative);
            return new ProjectRecoveryApproval(this,policy);
        }
        public ProjectRecoveryResult Publish(ProjectRecoveryApproval approval,Func<LabProject> readback,
            Action<LabProject> publish,Action<LabProject> preflight=null)
        {
            if(approval==null) throw new ArgumentNullException(nameof(approval));
            if(readback==null) throw new ArgumentNullException(nameof(readback));
            if(publish==null) throw new ArgumentNullException(nameof(publish));
            if(_publishing) throw new InvalidOperationException("Recursive whole-document recovery is not allowed.");
            approval.Consume(this);
            _publishing=true;
            try
            {
                var journal=new ProjectPublicationJournal(_plan.Before());
                var receipt=journal.Apply(_plan.Label,_plan.Before(),p=>_plan.After(),readback,publish,preflight);
                return new ProjectRecoveryResult(receipt,journal);
            }
            finally { _publishing=false; }
        }
        public string Describe()
        {
            var text=new StringBuilder("Explicit whole-document recovery draft\n");
            text.Append("Choice: ").AppendLine(Choice.ToString());
            text.Append("Current SHA256: ").AppendLine(BeforeFingerprint);
            text.Append("Target SHA256: ").AppendLine(TargetFingerprint);
            text.Append("Workspace-edited sections replaced: ").AppendLine(string.Join(", ",_losses));
            text.AppendLine(Changes.Describe());
            text.Append("Recovery does not merge independent-looking fields. Confirm the exact current and target documents. ");
            text.Append("Approval covers one publication attempt and cannot bypass stale-document checks or external preflight. ");
            text.Append("On acceptance, keep the returned new journal to make the replaced workspace undoable; archived history is not imported. ");
            text.Append("No solver trajectory, selection or chart acceptance is restored.");
            return text.ToString();
        }
    }
}
