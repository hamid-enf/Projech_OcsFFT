using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum ProjectHistoryDirection
    {
        Undo,
        Redo
    }
    public sealed class ProjectHistoryReviewStep
    {
        public int Ordinal { get; }
        public int EntryIndex { get; }
        public string Label { get; }
        public string BeforeFingerprint { get; }
        public string AfterFingerprint { get; }
        public ProjectDocumentChangeInventory Changes { get; }
        internal ProjectHistoryReviewStep(int ordinal,int index,ProjectPublicationPlan plan)
        {
            Ordinal=ordinal;
            EntryIndex=index;
            Label=plan.Label;
            BeforeFingerprint=plan.BeforeFingerprint;
            AfterFingerprint=plan.AfterFingerprint;
            Changes=plan.InspectChanges();
        }
    }
    /// <summary>
    /// Bounded inspection of a prospective replay path. This has no publisher,
    /// no cursor mutation and no authority to acknowledge an operation.
    /// Net changes can be empty even when intermediate steps change documents.
    /// </summary>
    public sealed class ProjectHistoryReview
    {
        private readonly ProjectPublicationPlan _endpointPlan;
        private readonly ReadOnlyCollection<ProjectHistoryReviewStep> _steps;
        public ProjectHistoryDirection Direction { get; }
        public int StartCursor { get; }
        public int TargetCursor { get; }
        public long ArchiveRevision { get; }
        public IReadOnlyList<ProjectHistoryReviewStep> Steps => _steps;
        public ProjectDocumentChangeInventory NetChanges { get; }
        public bool AnyIntermediateRuntimeInvalidation => _steps.Any(s=>s.Changes.RequiresFreshRuntimeAcceptance);
        public string BeforeFingerprint => _endpointPlan.BeforeFingerprint;
        public string AfterFingerprint => _endpointPlan.AfterFingerprint;
        private ProjectHistoryReview(ProjectHistoryArchive archive,ProjectHistoryDirection direction,int count)
        {
            if(archive==null) throw new ArgumentNullException(nameof(archive));
            if(!Enum.IsDefined(typeof(ProjectHistoryDirection),direction))
                throw new ArgumentException("Supported history review direction required.");
            int available=direction==ProjectHistoryDirection.Undo?archive.UndoCount:archive.RedoCount;
            if(count<=0||count>available)
                throw new ArgumentOutOfRangeException(nameof(count),"Review count must select available history entries.");
            Direction=direction;
            StartCursor=archive.Cursor;
            TargetCursor=direction==ProjectHistoryDirection.Undo?StartCursor-count:StartCursor+count;
            ArchiveRevision=archive.Revision;
            var steps=new List<ProjectHistoryReviewStep>();
            LabProject target=null;
            string previous=archive.CurrentFingerprint;
            for(int ordinal=0;ordinal<count;ordinal++)
            {
                int index=direction==ProjectHistoryDirection.Undo?StartCursor-1-ordinal:StartCursor+ordinal;
                var stored=archive.Entries[index];
                string label=direction==ProjectHistoryDirection.Undo
                    ?"Undo "+stored.Label.Substring(0,Math.Min(stored.Label.Length,295)):stored.Label;
                var plan=direction==ProjectHistoryDirection.Undo?stored.Reverse(label):stored;
                if(!string.Equals(previous,plan.BeforeFingerprint,StringComparison.Ordinal))
                    throw new InvalidOperationException("History review path is not contiguous with current document.");
                steps.Add(new ProjectHistoryReviewStep(ordinal+1,index,plan));
                previous=plan.AfterFingerprint;
                target=plan.After();
            }
            _steps=steps.AsReadOnly();
            _endpointPlan=new ProjectPublicationPlan("Review "+direction+" "+count.ToString(CultureInfo.InvariantCulture)+" document edits",
                archive.Current(),target);
            NetChanges=_endpointPlan.InspectChanges();
        }
        public static ProjectHistoryReview Inspect(ProjectHistoryArchive archive,ProjectHistoryDirection direction,int count=1)
        {
            return new ProjectHistoryReview(archive,direction,count);
        }
        public IReadOnlyList<string> ChangedSections => Array.AsReadOnly(_steps
            .SelectMany(s=>s.Changes.Sections).Select(s=>s.Name)
            .Distinct(StringComparer.Ordinal).OrderBy(s=>s,StringComparer.Ordinal).ToArray());
        public void RequireOnlySections(IEnumerable<string> allowedSections)
        {
            if(allowedSections==null) throw new ArgumentNullException(nameof(allowedSections));
            var allowed=new List<string>();
            foreach(string name in allowedSections)
            {
                if(allowed.Count==64)
                    throw new ArgumentException("History path section contract exceeds 64 names.");
                allowed.Add(name);
            }
            // Validate names and endpoint contract even when there is no net
            // change. Then inspect every intermediate operation independently.
            NetChanges.RequireOnlySections(allowed);
            foreach(var step in _steps) step.Changes.RequireOnlySections(allowed);
        }
        public void RequireCurrentArchive(ProjectHistoryArchive archive)
        {
            if(archive==null) throw new ArgumentNullException(nameof(archive));
            if(archive.Revision!=ArchiveRevision||archive.Cursor!=StartCursor||
                !string.Equals(archive.CurrentFingerprint,BeforeFingerprint,StringComparison.Ordinal))
                throw new InvalidOperationException("Replay path review no longer describes this archive generation and cursor.");
            var fresh=Inspect(archive,Direction,_steps.Count);
            for(int index=0;index<_steps.Count;index++)
            {
                var expected=_steps[index];
                var actual=fresh.Steps[index];
                if(expected.EntryIndex!=actual.EntryIndex||expected.Label!=actual.Label||
                    expected.BeforeFingerprint!=actual.BeforeFingerprint||expected.AfterFingerprint!=actual.AfterFingerprint)
                    throw new InvalidOperationException("Replay path differs despite matching current-document identity.");
            }
        }
        public LabProject Before() => _endpointPlan.Before();
        public LabProject Target() => _endpointPlan.After();
        public bool MatchesCurrent(LabProject authoritative) => _endpointPlan.MatchesBefore(authoritative);
        private static string Csv(string text)
        {
            text=text??"";
            // Protect spreadsheet consumers without modifying retained labels.
            string trimmed=text.TrimStart();
            if(trimmed.Length!=0&&"=+-@".IndexOf(trimmed[0])>=0) text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }
        public string StepCsv()
        {
            var text=new StringBuilder();
            text.AppendLine("ordinal,entry_index,direction,label,before_sha256,after_sha256,changed_sections,runtime_invalidation_required");
            foreach(var step in _steps)
            {
                text.Append(step.Ordinal.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(step.EntryIndex.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(Csv(Direction.ToString())).Append(',');
                text.Append(Csv(step.Label)).Append(',');
                text.Append(Csv(step.BeforeFingerprint)).Append(',');
                text.Append(Csv(step.AfterFingerprint)).Append(',');
                text.Append(Csv(string.Join(";",step.Changes.Sections.Select(s=>s.Name)))).Append(',');
                text.AppendLine(step.Changes.RequiresFreshRuntimeAcceptance?"true":"false");
            }
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.Append("Document replay path review: ").AppendLine(Direction.ToString());
            text.Append("Archive revision: ").AppendLine(ArchiveRevision.ToString(CultureInfo.InvariantCulture));
            text.Append("Cursor: ").Append(StartCursor.ToString(CultureInfo.InvariantCulture));
            text.Append(" -> ").AppendLine(TargetCursor.ToString(CultureInfo.InvariantCulture));
            foreach(var step in _steps)
            {
                text.Append(step.Ordinal.ToString(CultureInfo.InvariantCulture)).Append(". ").AppendLine(step.Label);
                text.Append("   ").Append(step.BeforeFingerprint).Append(" -> ").AppendLine(step.AfterFingerprint);
                text.Append("   Changed sections: ").AppendLine(string.Join(", ",step.Changes.Sections.Select(s=>s.Name)));
            }
            text.Append("Intermediate runtime invalidation required: ").AppendLine(AnyIntermediateRuntimeInvalidation.ToString());
            text.AppendLine("NET ENDPOINT CHANGES");
            text.AppendLine(NetChanges.Describe());
            text.Append("Review only. No document was published, no cursor was advanced and no solver record was accepted. ");
            text.Append("An empty net endpoint difference does not erase intermediate invalidation or publication obligations.");
            return text.ToString();
        }
    }
}
