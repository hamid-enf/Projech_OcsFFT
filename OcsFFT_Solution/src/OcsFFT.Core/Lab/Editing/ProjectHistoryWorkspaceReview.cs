using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum ProjectHistoryWorkspaceMatch
    {
        ArchiveCurrent,
        UniqueRetainedEndpoint,
        RepeatedRetainedEndpoint,
        NoRetainedEndpoint
    }
    /// <summary>
    /// Inspection only: matching a past endpoint does not replay skipped edits,
    /// authorize a different cursor, prove ancestry or import history.
    /// </summary>
    public sealed class ProjectHistoryWorkspaceReview
    {
        private readonly ProjectHistoryArchive _archive;
        private readonly ReadOnlyCollection<int> _matchingCursors;
        public ProjectDocumentConflictReview Conflict { get; }
        public ProjectHistoryWorkspaceMatch Match { get; }
        public IReadOnlyList<int> MatchingCursors => _matchingCursors;
        public int ArchiveCursor => _archive.Cursor;
        public long ArchiveRevision => _archive.Revision;
        public bool CanImportUnchangedArchive => Match==ProjectHistoryWorkspaceMatch.ArchiveCurrent;
        public string WorkspaceFingerprint => Conflict.WorkspaceFingerprint;
        private ProjectHistoryWorkspaceReview(ProjectHistoryArchive archive,LabProject workspace)
        {
            _archive=archive??throw new ArgumentNullException(nameof(archive));
            var baseline=archive.Entries.Count==0?archive.Current():archive.Entries[0].Before();
            Conflict=ProjectDocumentConflictReview.Inspect(baseline,archive.Current(),workspace);
            var matches=new List<int>();
            if(archive.Entries.Count==0)
            {
                if(archive.CurrentFingerprint==WorkspaceFingerprint) matches.Add(0);
            }
            else
            {
                if(archive.Entries[0].BeforeFingerprint==WorkspaceFingerprint) matches.Add(0);
                for(int index=0;index<archive.Entries.Count;index++)
                    if(archive.Entries[index].AfterFingerprint==WorkspaceFingerprint) matches.Add(index+1);
            }
            _matchingCursors=matches.AsReadOnly();
            Match=archive.CurrentFingerprint==WorkspaceFingerprint?ProjectHistoryWorkspaceMatch.ArchiveCurrent:
                matches.Count==0?ProjectHistoryWorkspaceMatch.NoRetainedEndpoint:
                matches.Count==1?ProjectHistoryWorkspaceMatch.UniqueRetainedEndpoint:ProjectHistoryWorkspaceMatch.RepeatedRetainedEndpoint;
        }
        public static ProjectHistoryWorkspaceReview Inspect(ProjectHistoryArchive archive,LabProject workspace)
        {
            return new ProjectHistoryWorkspaceReview(archive,workspace);
        }
        public int RequireUniqueRetainedCursor()
        {
            if(_matchingCursors.Count!=1)
                throw new InvalidOperationException("A unique retained endpoint was not found. Repeated documents must not be assigned an inferred cursor.");
            return _matchingCursors[0];
        }
        public void RequireUnchangedArchiveImport(LabProject authoritative)
        {
            Conflict.RequireWorkspace(authoritative);
            if(!CanImportUnchangedArchive)
                throw new InvalidOperationException("Only the archive's exact current document permits unchanged history import; matching a different retained endpoint is not enough.");
        }
        public ProjectDocumentRecovery PrepareRecovery(ProjectRecoveryChoice choice)
        {
            return ProjectDocumentRecovery.Prepare(Conflict,choice);
        }
        public string Describe()
        {
            var text=new StringBuilder("History/workspace alignment review\n");
            text.Append("Match: ").AppendLine(Match.ToString());
            text.Append("Archive revision: ").AppendLine(ArchiveRevision.ToString(CultureInfo.InvariantCulture));
            text.Append("Archive cursor: ").AppendLine(ArchiveCursor.ToString(CultureInfo.InvariantCulture));
            text.Append("Matching retained cursors: ").AppendLine(string.Join(", ",_matchingCursors));
            text.Append("Unchanged archive import permitted: ").AppendLine(CanImportUnchangedArchive.ToString());
            text.AppendLine(Conflict.Describe());
            text.Append("Matching another retained endpoint is diagnostic only. No cursor, current document or accepted generation was changed. ");
            text.Append("The comparison baseline is the oldest retained endpoint, not necessarily the original project or a proven common ancestor.");
            return text.ToString();
        }
    }
}
