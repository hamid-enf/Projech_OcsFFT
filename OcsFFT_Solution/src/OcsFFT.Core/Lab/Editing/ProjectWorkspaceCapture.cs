using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Immutable, journal-bound review of edits made by legacy UI authors.
    /// Capture keeps the earlier undo path; unlike Reset it is an ordinary
    /// reversible history boundary. Approval belongs to the calling UI.
    /// </summary>
    public sealed class ProjectWorkspaceCapture
    {
        private readonly ProjectPublicationJournal _owner;
        private readonly ProjectPublicationPlan _plan;
        private readonly int _cursor;
        public long Revision { get; }
        public int RedoEntries { get; }
        public bool ChangesDocument => _plan.ChangesDocument;
        public string BeforeFingerprint => _plan.BeforeFingerprint;
        public string AfterFingerprint => _plan.AfterFingerprint;

        internal ProjectWorkspaceCapture(ProjectPublicationJournal owner,
            long revision, int cursor, ProjectPublicationPlan plan, int redoEntries)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Revision = revision;
            _cursor = cursor;
            RedoEntries = redoEntries;
        }

        internal void RequireOwner(ProjectPublicationJournal owner, long revision,
            int cursor, LabProject current)
        {
            if(!ReferenceEquals(owner, _owner))
                throw new ArgumentException("Workspace review belongs to another document journal.");
            if(Revision != revision || _cursor != cursor)
                throw new ArgumentException("Journal advanced after workspace review; review the current delta again.");
            if(!_plan.MatchesBefore(current))
                throw new ArgumentException("Reviewed history baseline no longer matches.");
        }

        internal ProjectPublicationPlan Plan()
        {
            return new ProjectPublicationPlan(_plan.Label, _plan.Before(), _plan.After());
        }

        public bool MatchesWorkspace(LabProject project)
        {
            return _plan.MatchesAfter(project);
        }

        public LabProject Before()
        {
            return _plan.Before();
        }

        public LabProject After()
        {
            return _plan.After();
        }

        public ProjectDocumentChangeInventory InspectChanges()
        {
            return _plan.InspectChanges();
        }

        public string Describe()
        {
            return "Review workspace edits for document history\n"
                + "Journal revision: " + Revision
                + "\nExisting undo entries are retained subject to the normal bounded-history budget."
                + "\nRedo entries replaced by this new branch: " + (ChangesDocument ? RedoEntries : 0)
                + "\nCapture does not execute, validate or certify an electrical solve."
                + "\nNo workspace content is changed by this review."
                + "\n\n" + InspectChanges().Describe();
        }
    }
}
