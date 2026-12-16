using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum ProjectConflictDisposition
    {
        ProposalOnly,
        WorkspaceOnly,
        Converged,
        Diverged
    }
    public sealed class ProjectConflictRecord
    {
        public string Section { get; }
        public string Key { get; }
        public bool IsSectionSummary { get; }
        public ProjectDocumentSectionKind SectionKind { get; }
        public ProjectConflictDisposition Disposition { get; }
        public bool BaselineExists { get; }
        public bool ProposalExists { get; }
        public bool WorkspaceExists { get; }
        public int BaselineCharacters { get; }
        public int ProposalCharacters { get; }
        public int WorkspaceCharacters { get; }
        public string BaselineDigest { get; }
        public string ProposalDigest { get; }
        public string WorkspaceDigest { get; }
        public bool ReplacingWithProposalLosesWorkspaceEdit => Disposition==ProjectConflictDisposition.WorkspaceOnly||
            Disposition==ProjectConflictDisposition.Diverged;
        public bool ProposalDiffersFromWorkspace => Disposition!=ProjectConflictDisposition.Converged;
        internal ProjectConflictRecord(string section,string key,bool summary,string baseline,string proposal,string workspace)
        {
            Section=section;
            Key=key;
            IsSectionSummary=summary;
            SectionKind=ProjectDocumentChangeInventory.Classify(section);
            BaselineExists=baseline!=null;
            ProposalExists=proposal!=null;
            WorkspaceExists=workspace!=null;
            BaselineCharacters=baseline?.Length??0;
            ProposalCharacters=proposal?.Length??0;
            WorkspaceCharacters=workspace?.Length??0;
            BaselineDigest=Digest(baseline);
            ProposalDigest=Digest(proposal);
            WorkspaceDigest=Digest(workspace);
            bool proposed=!Same(baseline,proposal);
            bool actual=!Same(baseline,workspace);
            if(!proposed&&!actual) throw new ArgumentException("Unchanged records are not conflicts or deltas.");
            Disposition=!proposed?ProjectConflictDisposition.WorkspaceOnly:
                !actual?ProjectConflictDisposition.ProposalOnly:
                Same(proposal,workspace)?ProjectConflictDisposition.Converged:ProjectConflictDisposition.Diverged;
        }
        private static bool Same(string first,string second) => string.Equals(first,second,StringComparison.Ordinal);
        private static string Digest(string text)
        {
            return text==null?"":Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
    }
    /// <summary>
    /// Three-document comparison, not a merge engine or proof of common ancestry.
    /// Summary rows cover every canonical top-level section. Keyed details cover
    /// components, nets, placements and values; other sections remain indivisible.
    /// No raw document field values are included in the report or CSV export.
    /// </summary>
    public sealed class ProjectDocumentConflictReview
    {
        public const int MaximumDetailRows=4096;
        public const int MaximumDisplayedDetails=32;
        private readonly ProjectPublicationPlan _proposal;
        private readonly ProjectPublicationPlan _workspace;
        private readonly ReadOnlyCollection<ProjectConflictRecord> _sections;
        private readonly ReadOnlyCollection<ProjectConflictRecord> _details;
        public IReadOnlyList<ProjectConflictRecord> Sections => _sections;
        public IReadOnlyList<ProjectConflictRecord> Details => _details;
        public int OmittedDetailRows { get; }
        public bool DetailRowsComplete => OmittedDetailRows==0;
        public string BaselineFingerprint => _proposal.BeforeFingerprint;
        public string ProposalFingerprint => _proposal.AfterFingerprint;
        public string WorkspaceFingerprint => _workspace.AfterFingerprint;
        public bool ProposalMatchesWorkspace => ProposalFingerprint==WorkspaceFingerprint;
        public bool WorkspaceMatchesBaseline => !_workspace.ChangesDocument;
        public bool ProposalMatchesBaseline => !_proposal.ChangesDocument;
        public bool HasDivergedSections => _sections.Any(r=>r.Disposition==ProjectConflictDisposition.Diverged);
        public bool ReplacingProposalLosesWorkspaceEdits => _sections.Any(r=>r.ReplacingWithProposalLosesWorkspaceEdit);
        public IReadOnlyList<string> OverwrittenWorkspaceSections => Array.AsReadOnly(_sections
            .Where(r=>r.ReplacingWithProposalLosesWorkspaceEdit).Select(r=>r.Section).ToArray());
        private ProjectDocumentConflictReview(LabProject baseline,LabProject proposal,LabProject workspace)
        {
            _proposal=new ProjectPublicationPlan("Compare proposal",baseline,proposal);
            _workspace=new ProjectPublicationPlan("Compare workspace",_proposal.Before(),workspace);
            using(var original=JsonDocument.Parse(ProjectPublicationPlan.Encode(_proposal.Before())))
            using(var proposed=JsonDocument.Parse(ProjectPublicationPlan.Encode(_proposal.After())))
            using(var actual=JsonDocument.Parse(ProjectPublicationPlan.Encode(_workspace.After())))
            {
                var first=Fields(original.RootElement);
                var second=Fields(proposed.RootElement);
                var third=Fields(actual.RootElement);
                var sections=new List<ProjectConflictRecord>();
                var details=new List<ProjectConflictRecord>();
                int omitted=0;
                foreach(string name in Union(first,second,third))
                {
                    string a=Raw(first,name),b=Raw(second,name),c=Raw(third,name);
                    if(a!=b||a!=c) sections.Add(new ProjectConflictRecord(name,"",true,a,b,c));
                    if(name!="components"&&name!="nets"&&name!="placements"&&name!="values") continue;
                    var oldMap=Records(first,name);
                    var proposedMap=Records(second,name);
                    var actualMap=Records(third,name);
                    foreach(string key in Union(oldMap,proposedMap,actualMap))
                    {
                        a=Raw(oldMap,key); b=Raw(proposedMap,key); c=Raw(actualMap,key);
                        if(a==b&&a==c) continue;
                        if(details.Count==MaximumDetailRows) { omitted++; continue; }
                        details.Add(new ProjectConflictRecord(name,key,false,a,b,c));
                    }
                }
                _sections=sections.AsReadOnly();
                _details=details.AsReadOnly();
                OmittedDetailRows=omitted;
            }
        }
        private static Dictionary<string,JsonElement> Fields(JsonElement root)
        {
            return root.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value,StringComparer.Ordinal);
        }
        private static string Raw(Dictionary<string,JsonElement> map,string key)
        {
            return map.TryGetValue(key,out var value)?value.GetRawText():null;
        }
        private static IEnumerable<string> Union(Dictionary<string,JsonElement> first,
            Dictionary<string,JsonElement> second,Dictionary<string,JsonElement> third)
        {
            return first.Keys.Concat(second.Keys).Concat(third.Keys).Distinct(StringComparer.Ordinal)
                .OrderBy(k=>k,StringComparer.Ordinal);
        }
        private static Dictionary<string,JsonElement> Records(Dictionary<string,JsonElement> fields,string section)
        {
            var result=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            if(!fields.TryGetValue(section,out var value)) return result;
            if(section=="placements"||section=="values") return Fields(value);
            foreach(var item in value.EnumerateArray())
                result.Add(item.GetProperty("id").GetString(),item);
            return result;
        }
        public static ProjectDocumentConflictReview Inspect(LabProject baseline,LabProject proposal,LabProject workspace)
        {
            return new ProjectDocumentConflictReview(baseline,proposal,workspace);
        }
        public LabProject Baseline() => _proposal.Before();
        public LabProject Proposal() => _proposal.After();
        public LabProject Workspace() => _workspace.After();
        public bool MatchesWorkspace(LabProject current) => _workspace.MatchesAfter(current);
        public void RequireWorkspace(LabProject current)
        {
            if(!MatchesWorkspace(current))
                throw new InvalidOperationException("Workspace changed after conflict review; inspect a fresh comparison before recovery.");
        }
        public void RequireCompleteDetails()
        {
            if(!DetailRowsComplete)
                throw new InvalidOperationException("Conflict detail row budget was reached. Section summaries are complete but keyed record details were omitted.");
        }
        private static string Csv(string text)
        {
            string trimmed=text.TrimStart();
            if(trimmed.Length!=0&&"=+-@".IndexOf(trimmed[0])>=0) text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }
        public string Csv()
        {
            var text=new StringBuilder("scope,section,key,disposition,baseline_exists,proposal_exists,workspace_exists,baseline_sha256,proposal_sha256,workspace_sha256,loses_workspace_edit\n");
            foreach(var row in _sections.Concat(_details))
            {
                text.Append(row.IsSectionSummary?"section":"record").Append(',');
                text.Append(Csv(row.Section)).Append(',').Append(Csv(row.Key)).Append(',');
                text.Append(row.Disposition).Append(',');
                text.Append(row.BaselineExists?"true":"false").Append(',');
                text.Append(row.ProposalExists?"true":"false").Append(',');
                text.Append(row.WorkspaceExists?"true":"false").Append(',');
                text.Append(row.BaselineDigest).Append(',').Append(row.ProposalDigest).Append(',').Append(row.WorkspaceDigest).Append(',');
                text.AppendLine(row.ReplacingWithProposalLosesWorkspaceEdit?"true":"false");
            }
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder("Three-document conflict review\n");
            text.Append("Comparison baseline SHA256: ").AppendLine(BaselineFingerprint);
            text.Append("Proposal SHA256: ").AppendLine(ProposalFingerprint);
            text.Append("Workspace SHA256: ").AppendLine(WorkspaceFingerprint);
            foreach(var row in _sections)
                text.Append(row.Section).Append(" — ").Append(row.Disposition)
                    .AppendLine(row.ReplacingWithProposalLosesWorkspaceEdit?" — replacement loses a workspace edit":"");
            foreach(var row in _details.Take(MaximumDisplayedDetails))
                text.Append("  ").Append(row.Section).Append('/').Append(row.Key).Append(" — ").AppendLine(row.Disposition.ToString());
            if(_details.Count>MaximumDisplayedDetails)
                text.Append("Additional captured keyed rows not displayed: ")
                    .AppendLine((_details.Count-MaximumDisplayedDetails).ToString(CultureInfo.InvariantCulture));
            text.Append("Keyed detail rows: ").Append(_details.Count.ToString(CultureInfo.InvariantCulture));
            text.Append("; omitted: ").AppendLine(OmittedDetailRows.ToString(CultureInfo.InvariantCulture));
            text.Append("No ancestry is inferred and no merge was performed. Different owner keys inside one section are not proof of electrical independence. ");
            text.Append("This is document comparison, not a safety or solver acceptance certificate. Exports include record identities and hashes, not raw values.");
            return text.ToString();
        }
    }
}
