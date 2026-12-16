using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Document history advances only after verified external publication. This
    /// journal owns documents, not accepted solver trajectories or WPF controls.
    /// All operations must be called serially by the owning UI dispatcher.
    /// </summary>
    public sealed class ProjectPublicationJournal
    {
        public const int MaximumEntries=48;
        public const long MaximumRetainedCharacters=8388608;
        private readonly List<ProjectPublicationPlan> _entries=new List<ProjectPublicationPlan>();
        private readonly ProjectDocumentPublisher _publisher=new ProjectDocumentPublisher();
        private string _current;
        private int _cursor;
        private bool _busy;
        public bool RequiresReset { get; private set; }
        public long Revision { get; private set; }
        public int UndoCount => _cursor;
        public int RedoCount => _entries.Count-_cursor;
        public bool CanUndo => !RequiresReset&&_cursor>0;
        public bool CanRedo => !RequiresReset&&_cursor<_entries.Count;
        public string UndoLabel => CanUndo?_entries[_cursor-1].Label:"";
        public string RedoLabel => CanRedo?_entries[_cursor].Label:"";
        public long RetainedCharacters => _entries.Sum(p=>p.RetainedCharacters);
        public ProjectPublicationReceipt LastReceipt { get; private set; }
        public ProjectPublicationJournal(LabProject initial)
        {
            _current=ProjectPublicationPlan.Encode(initial);
        }
        private void RequireIdle()
        {
            if(_busy) throw new InvalidOperationException("A publication cannot recursively change its own journal.");
            if(RequiresReset) throw new InvalidOperationException("Publication journal requires explicit reset from the authoritative workspace after failed recovery.");
        }
        private static LabProject Decode(string text)
        {
            var read=LabProject.FromJson(text);
            if(!read.Ok) throw new InvalidOperationException("Private journal snapshot cannot reopen: "+read.Detail);
            return read.Project;
        }
        public LabProject Snapshot() => Decode(_current);
        public bool Matches(LabProject current)
        {
            return string.Equals(_current,ProjectPublicationPlan.Encode(current),StringComparison.Ordinal);
        }
        public void Reset(LabProject authoritative)
        {
            if(_busy) throw new InvalidOperationException("Cannot reset a journal during publication.");
            string encoded=ProjectPublicationPlan.Encode(authoritative);
            long revision=checked(Revision+1);
            _entries.Clear();
            _cursor=0;
            _current=encoded;
            RequiresReset=false;
            LastReceipt=null;
            Revision=revision;
        }
        private void ObserveFailure(ProjectPublicationReceipt receipt,Func<LabProject> readback)
        {
            LastReceipt=receipt;
            if(receipt.Outcome==ProjectPublicationOutcome.RecoveryFailed)
            {
                RequiresReset=true;
                return;
            }
            if(receipt.Accepted) return;
            try
            {
                if(!Matches(readback())) RequiresReset=true;
            }
            catch(Exception) { RequiresReset=true; }
        }
        private static List<ProjectPublicationPlan> Trim(List<ProjectPublicationPlan> entries)
        {
            long budget=entries.Sum(p=>p.RetainedCharacters);
            while(entries.Count>1&&(entries.Count>MaximumEntries||budget>MaximumRetainedCharacters))
            {
                budget-=entries[0].RetainedCharacters;
                entries.RemoveAt(0);
            }
            if(budget>MaximumRetainedCharacters)
                throw new ArgumentException("One publication exceeds bounded undo-history storage; nothing was published.");
            return entries;
        }
        public ProjectPublicationReceipt Apply(string label,LabProject authoritative,
            Func<LabProject,LabProject> edit,Func<LabProject> readback,Action<LabProject> publish,
            Action<LabProject> preflight=null)
        {
            RequireIdle();
            ProjectPublicationPlan.RequireLabel(label);
            if(edit==null) throw new ArgumentNullException(nameof(edit));
            if(readback==null) throw new ArgumentNullException(nameof(readback));
            if(publish==null) throw new ArgumentNullException(nameof(publish));
            _busy=true;
            try
            {
                if(!Matches(authoritative))
                    throw new ArgumentException("Journal differs from authoritative document; explicitly reset before editing a replaced workspace.");
                var candidate=edit(Snapshot())??throw new ArgumentException("Edit did not return a complete candidate document.");
                var plan=new ProjectPublicationPlan(label,Snapshot(),candidate);
                var next=new List<ProjectPublicationPlan>(_entries.Take(_cursor));
                if(plan.ChangesDocument) next.Add(plan);
                if(plan.ChangesDocument) Trim(next);
                long revision=plan.ChangesDocument?checked(Revision+1):Revision;
                var receipt=_publisher.Publish(plan,readback,publish,preflight);
                if(!receipt.Accepted)
                {
                    ObserveFailure(receipt,readback);
                    return receipt;
                }
                if(receipt.Outcome==ProjectPublicationOutcome.Applied)
                {
                    string accepted=ProjectPublicationPlan.Encode(plan.After());
                    _entries.Clear();
                    _entries.AddRange(next);
                    _cursor=next.Count;
                    _current=accepted;
                    Revision=revision;
                }
                LastReceipt=receipt;
                return receipt;
            }
            finally { _busy=false; }
        }
        /// <summary>
        /// Review a legacy authoring delta without dropping any undo entries.
        /// The caller must obtain explicit user approval before capture. This
        /// does not certify or replay external mutations as a new publication.
        /// </summary>
        public ProjectWorkspaceCapture ReviewWorkspaceCapture(LabProject authoritative)
        {
            RequireIdle();
            return new ProjectWorkspaceCapture(this, Revision, _cursor,
                new ProjectPublicationPlan("Capture reviewed workspace edits", Snapshot(), authoritative),
                RedoCount);
        }

        public void CaptureWorkspace(ProjectWorkspaceCapture review,
            Func<LabProject> readback, bool approveRedoReplacement)
        {
            RequireIdle();
            if(review == null) throw new ArgumentNullException(nameof(review));
            if(readback == null) throw new ArgumentNullException(nameof(readback));
            _busy = true;
            try
            {
                review.RequireOwner(this, Revision, _cursor, Snapshot());
                if(!review.MatchesWorkspace(readback()))
                    throw new ArgumentException("Workspace changed after review; no history was captured.");
                if(!review.ChangesDocument) return;
                if(review.RedoEntries > 0 && !approveRedoReplacement)
                    throw new ArgumentException("Capturing a new branch requires explicit approval to replace the redo tail.");
                var plan = review.Plan();
                var next = new List<ProjectPublicationPlan>(_entries.Take(_cursor));
                next.Add(plan);
                Trim(next);
                long revision = checked(Revision + 1);
                string encoded = ProjectPublicationPlan.Encode(plan.After());
                // Read twice around canonicalization and budget validation.
                // No journal field changes before all fallible work completes.
                if(!review.MatchesWorkspace(readback()))
                    throw new ArgumentException("Workspace changed while capture was being verified.");
                _entries.Clear();
                _entries.AddRange(next);
                _cursor = next.Count;
                _current = encoded;
                Revision = revision;
                // Capturing existing edits is not an external publication.
                LastReceipt = null;
            }
            finally { _busy = false; }
        }

        public ProjectPublicationPlan ReviewUndo()
        {
            RequireIdle();
            if(!CanUndo) throw new InvalidOperationException("No document publication to inspect for undo.");
            var original=_entries[_cursor-1];
            string label="Undo "+original.Label.Substring(0,Math.Min(original.Label.Length,295));
            return original.Reverse(label);
        }
        public ProjectPublicationPlan ReviewRedo()
        {
            RequireIdle();
            if(!CanRedo) throw new InvalidOperationException("No document publication to inspect for redo.");
            return _entries[_cursor];
        }
        private ProjectPublicationReceipt Replay(bool redo,Func<LabProject> readback,
            Action<LabProject> publish,Action<LabProject> preflight)
        {
            RequireIdle();
            if(readback==null) throw new ArgumentNullException(nameof(readback));
            if(publish==null) throw new ArgumentNullException(nameof(publish));
            if(redo?!CanRedo:!CanUndo)
                throw new InvalidOperationException(redo?"No document publication to redo.":"No document publication to undo.");
            _busy=true;
            try
            {
                var original=redo?_entries[_cursor]:_entries[_cursor-1];
                var undoLabel="Undo "+original.Label.Substring(0,Math.Min(original.Label.Length,295));
                var plan=redo?original:original.Reverse(undoLabel);
                long revision=checked(Revision+1);
                var receipt=_publisher.Publish(plan,readback,publish,preflight);
                if(!receipt.Accepted)
                {
                    ObserveFailure(receipt,readback);
                    return receipt;
                }
                _current=ProjectPublicationPlan.Encode(plan.After());
                _cursor+=redo?1:-1;
                Revision=revision;
                LastReceipt=receipt;
                return receipt;
            }
            finally { _busy=false; }
        }
        public ProjectPublicationReceipt Undo(Func<LabProject> readback,Action<LabProject> publish,
            Action<LabProject> preflight=null)
        {
            return Replay(false,readback,publish,preflight);
        }
        public ProjectPublicationReceipt Redo(Func<LabProject> readback,Action<LabProject> publish,
            Action<LabProject> preflight=null)
        {
            return Replay(true,readback,publish,preflight);
        }
        public ProjectHistoryArchive ExportArchive(LabProject authoritative)
        {
            RequireIdle();
            if(!Matches(authoritative))
                throw new ArgumentException("Cannot export history for a different authoritative document.");
            return new ProjectHistoryArchive(_entries,_cursor,Revision,Snapshot());
        }
        public static ProjectPublicationJournal FromArchive(ProjectHistoryArchive archive,LabProject authoritative)
        {
            if(archive==null) throw new ArgumentNullException(nameof(archive));
            if(!archive.MatchesCurrent(authoritative))
                throw new ArgumentException("Archive current document differs from the authoritative workspace; history was not restored.");
            var journal=new ProjectPublicationJournal(archive.Current());
            journal._entries.AddRange(archive.Entries);
            journal._cursor=archive.Cursor;
            journal.Revision=archive.Revision;
            return journal;
        }
        public string Describe()
        {
            return "Verified document publication journal\nRevision: "+Revision+
                "\nUndo entries: "+UndoCount+"; redo entries: "+RedoCount+
                "\nRetained document characters: "+RetainedCharacters+
                "\nRequires authoritative reset: "+RequiresReset+
                "\nSolver publications, selection, viewport and interaction state are separate owners.";
        }
    }
}
