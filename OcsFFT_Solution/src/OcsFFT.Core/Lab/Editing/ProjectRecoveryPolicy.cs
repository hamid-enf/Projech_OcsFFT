using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Optional conservative guards on a complete recovery target. This never
    /// extracts permitted fields to manufacture a partial project. Component
    /// record preservation is not preservation of every physical construction:
    /// physicalNetwork and values remain separately owned document sections.
    /// </summary>
    public sealed class ProjectRecoveryPolicy
    {
        private readonly ReadOnlyCollection<string> _sections;
        public bool RestrictsSections { get; }
        public IReadOnlyList<string> AllowedChangedSections => _sections;
        public bool ForbidWorkspaceEditLoss { get; }
        public bool PreserveExistingComponentRecords { get; }
        public bool RequireCompleteKeyedDetails { get; }
        public ProjectRecoveryPolicy(IEnumerable<string> allowedChangedSections=null,bool forbidWorkspaceEditLoss=false,
            bool preserveExistingComponentRecords=false,bool requireCompleteKeyedDetails=false)
        {
            RestrictsSections=allowedChangedSections!=null;
            var sections=new List<string>();
            if(allowedChangedSections!=null)
            {
                foreach(string section in allowedChangedSections)
                {
                    if(sections.Count==64) throw new ArgumentException("Recovery policy section budget exceeded.");
                    if(string.IsNullOrWhiteSpace(section)||section.Length>160)
                        throw new ArgumentException("Bounded explicit recovery policy section names required.");
                    if(sections.Contains(section,StringComparer.Ordinal))
                        throw new ArgumentException("Duplicate recovery policy section: "+section);
                    sections.Add(section);
                }
            }
            _sections=Array.AsReadOnly(sections.OrderBy(s=>s,StringComparer.Ordinal).ToArray());
            ForbidWorkspaceEditLoss=forbidWorkspaceEditLoss;
            PreserveExistingComponentRecords=preserveExistingComponentRecords;
            RequireCompleteKeyedDetails=requireCompleteKeyedDetails;
        }
        public static ProjectRecoveryPolicy WholeDocument => new ProjectRecoveryPolicy();
        public static ProjectRecoveryPolicy NoWorkspaceEditLoss => new ProjectRecoveryPolicy(forbidWorkspaceEditLoss:true);
        public static ProjectRecoveryPolicy PlacementRecordsOnly => new ProjectRecoveryPolicy(new[] {"placements"},
            preserveExistingComponentRecords:true,requireCompleteKeyedDetails:true);
        public void RequireAllowed(ProjectDocumentRecovery draft)
        {
            if(draft==null) throw new ArgumentNullException(nameof(draft));
            if(RestrictsSections) draft.Changes.RequireOnlySections(_sections);
            if(ForbidWorkspaceEditLoss&&draft.WorkspaceEditsReplaced.Count!=0)
                throw new InvalidOperationException("Recovery policy forbids replacing workspace edits, even with explicit loss consent.");
            if(RequireCompleteKeyedDetails) draft.Review.RequireCompleteDetails();
            if(PreserveExistingComponentRecords)
            {
                var changes=draft.Changes;
                if(changes.RemovedOwners.Count!=0||changes.ChangedOwnerRecords.Count!=0)
                    throw new InvalidOperationException("Recovery policy requires existing workspace component records to remain unchanged.");
            }
        }
        public string Describe()
        {
            var text=new StringBuilder("Whole-target recovery constraints\n");
            text.Append("Allowed changed sections: ").AppendLine(RestrictsSections?string.Join(", ",_sections):"unrestricted");
            text.Append("Forbid workspace edit loss: ").AppendLine(ForbidWorkspaceEditLoss.ToString());
            text.Append("Preserve existing component records: ").AppendLine(PreserveExistingComponentRecords.ToString());
            text.Append("Require complete keyed details: ").AppendLine(RequireCompleteKeyedDetails.ToString());
            text.Append("Constraints reject the entire target; they never merge allowed fields or certify electrical independence.");
            return text.ToString();
        }
    }
}
