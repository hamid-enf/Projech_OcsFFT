using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum ProjectPublicationOutcome
    {
        NoChange,
        Applied,
        RefusedBeforePublication,
        FailedAndRecovered,
        RecoveryFailed
    }
    public sealed class ProjectPublicationReceipt
    {
        public string Label { get; }
        public ProjectPublicationOutcome Outcome { get; }
        public string Failure { get; }
        public string RecoveryFailure { get; }
        public bool PublicationAttempted { get; }
        public bool RecoveryAttempted { get; }
        public bool Accepted => Outcome==ProjectPublicationOutcome.Applied||Outcome==ProjectPublicationOutcome.NoChange;
        internal ProjectPublicationReceipt(string label,ProjectPublicationOutcome outcome,
            string failure,string recoveryFailure,bool attempted,bool recovery)
        {
            Label=label;
            Outcome=outcome;
            Failure=failure;
            RecoveryFailure=recoveryFailure;
            PublicationAttempted=attempted;
            RecoveryAttempted=recovery;
        }
        public void RequireAccepted()
        {
            if(!Accepted)
                throw new InvalidOperationException(Describe());
        }
        public string Describe()
        {
            return "Project publication: "+Label+" — "+Outcome+
                (Failure==null?"":"\nPublication refusal: "+Failure)+
                (RecoveryFailure==null?"":"\nRecovery refusal: "+RecoveryFailure)+
                (Outcome==ProjectPublicationOutcome.RecoveryFailed
                    ?"\nWorkspace recovery is unverified. Stop editing and inspect the authoritative document before retrying."
                    :"\nReceipt covers serialized document readback only, not rendering, selection, history or solver acceptance.");
        }
    }
    /// <summary>
    /// Immutable before/after documents, verified around an external publisher.
    /// Nothing is called atomic merely because the publish callback returned.
    /// The caller must supply an authoritative readback, not a cached candidate.
    /// </summary>
    public sealed class ProjectPublicationPlan
    {
        public const int MaximumDocumentCharacters=4194304;
        private readonly string _before;
        private readonly string _after;
        public string Label { get; }
        public string BeforeFingerprint { get; }
        public string AfterFingerprint { get; }
        public bool ChangesDocument => !string.Equals(_before,_after,StringComparison.Ordinal);
        public long RetainedCharacters => (long)_before.Length+_after.Length;
        public ProjectPublicationPlan(string label,LabProject before,LabProject after)
        {
            RequireLabel(label);
            Label=label;
            _before=Encode(before);
            _after=Encode(after);
            BeforeFingerprint=Hash(_before);
            AfterFingerprint=Hash(_after);
        }
        internal static void RequireLabel(string label)
        {
            if(string.IsNullOrWhiteSpace(label)||label.Length>300)
                throw new ArgumentException("A bounded nonempty publication label is required.");
        }
        private static string Hash(string text)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
        internal static string Encode(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            string text=project.ToJson();
            if(text.Length>MaximumDocumentCharacters)
                throw new ArgumentException("Publication document exceeds four-megacharacter snapshot budget.");
            var reopened=LabProject.FromJson(text);
            if(!reopened.Ok)
                throw new ArgumentException("Publication document cannot be reopened: "+reopened.Detail);
            // Compare canonical strict round trips, not caller field ordering.
            string canonical=reopened.Project.ToJson();
            if(canonical.Length>MaximumDocumentCharacters)
                throw new ArgumentException("Canonical publication document exceeds snapshot budget.");
            return canonical;
        }
        private static LabProject Decode(string text)
        {
            var reopened=LabProject.FromJson(text);
            if(!reopened.Ok) throw new InvalidOperationException("Private publication snapshot cannot be reopened: "+reopened.Detail);
            return reopened.Project;
        }
        public LabProject Before() => Decode(_before);
        public LabProject After() => Decode(_after);
        public bool MatchesBefore(LabProject project)
        {
            return string.Equals(_before,Encode(project),StringComparison.Ordinal);
        }
        public bool MatchesAfter(LabProject project)
        {
            return string.Equals(_after,Encode(project),StringComparison.Ordinal);
        }
        public ProjectDocumentChangeInventory InspectChanges()
        {
            return ProjectDocumentChangeInventory.Inspect(Before(),After());
        }
        public ProjectPublicationPlan Reverse(string label)
        {
            return new ProjectPublicationPlan(label,After(),Before());
        }
        private static string FirstDifference(JsonElement expected,JsonElement actual,string path)
        {
            if(expected.ValueKind!=actual.ValueKind)
                return path+" (JSON value kind changed from "+expected.ValueKind+" to "+actual.ValueKind+")";
            if(expected.ValueKind==JsonValueKind.Object)
            {
                foreach(var property in expected.EnumerateObject())
                {
                    if(!actual.TryGetProperty(property.Name,out var other))
                        return path+"."+property.Name+" (field was removed)";
                    string difference=FirstDifference(property.Value,other,path+"."+property.Name);
                    if(difference!=null) return difference;
                }
                foreach(var property in actual.EnumerateObject())
                    if(!expected.TryGetProperty(property.Name,out _))
                        return path+"."+property.Name+" (field was added)";
                return null;
            }
            if(expected.ValueKind==JsonValueKind.Array)
            {
                int count=Math.Min(expected.GetArrayLength(),actual.GetArrayLength());
                for(int i=0;i<count;i++)
                {
                    string difference=FirstDifference(expected[i],actual[i],path+"["+i+"]");
                    if(difference!=null) return difference;
                }
                return expected.GetArrayLength()==actual.GetArrayLength()
                    ?null:path+" (array length changed from "+expected.GetArrayLength()+" to "+actual.GetArrayLength()+")";
            }
            return string.Equals(expected.GetRawText(),actual.GetRawText(),StringComparison.Ordinal)
                ?null:path+" (value changed)";
        }
        private static string DescribeFirstDifference(string expectedJson,string actualJson)
        {
            using(var expected=JsonDocument.Parse(expectedJson))
            using(var actual=JsonDocument.Parse(actualJson))
            {
                string difference=FirstDifference(expected.RootElement,actual.RootElement,"$");
                return difference==null
                    ?"Canonical documents differ, but no first field difference was found."
                    :"First readback difference: "+difference+". Expected document "+expectedJson.Length
                        +" characters; authoritative readback "+actualJson.Length+" characters.";
            }
        }
        internal ProjectPublicationReceipt Execute(Func<LabProject> readback,Action<LabProject> publish,
            Action<LabProject> preflight)
        {
            bool attempted=false;
            try
            {
                if(!MatchesBefore(readback()))
                    throw new ArgumentException("Authoritative document changed after preparation; no stale publication was applied.");
                if(!ChangesDocument)
                    return new ProjectPublicationReceipt(Label,ProjectPublicationOutcome.NoChange,null,null,false,false);
                preflight?.Invoke(After());
                // Preflight is not permitted to mutate the real workspace either.
                if(!MatchesBefore(readback()))
                    throw new ArgumentException("Authoritative document changed during preflight; publication refused.");
                attempted=true;
                publish(After());
                string authoritative=Encode(readback());
                if(!string.Equals(_after,authoritative,StringComparison.Ordinal))
                    throw new InvalidOperationException("Publisher returned without the exact proposed document being authoritative. "
                        +DescribeFirstDifference(_after,authoritative));
                return new ProjectPublicationReceipt(Label,ProjectPublicationOutcome.Applied,null,null,true,false);
            }
            catch(Exception publication)
            {
                if(!attempted)
                    return new ProjectPublicationReceipt(Label,ProjectPublicationOutcome.RefusedBeforePublication,
                        publication.Message,null,false,false);
                try
                {
                    publish(Before());
                    if(!MatchesBefore(readback()))
                        throw new InvalidOperationException("Recovery callback returned but authoritative readback differs from the original document.");
                    return new ProjectPublicationReceipt(Label,ProjectPublicationOutcome.FailedAndRecovered,
                        publication.Message,null,true,true);
                }
                catch(Exception recovery)
                {
                    return new ProjectPublicationReceipt(Label,ProjectPublicationOutcome.RecoveryFailed,
                        publication.Message,recovery.Message,true,true);
                }
            }
        }
    }
    /// <summary>One publisher rejects recursive publications, including from readback and recovery.</summary>
    public sealed class ProjectDocumentPublisher
    {
        private bool _busy;
        public bool IsPublishing => _busy;
        public ProjectPublicationReceipt Publish(ProjectPublicationPlan plan,Func<LabProject> readback,
            Action<LabProject> publish,Action<LabProject> preflight=null)
        {
            if(plan==null) throw new ArgumentNullException(nameof(plan));
            if(readback==null) throw new ArgumentNullException(nameof(readback));
            if(publish==null) throw new ArgumentNullException(nameof(publish));
            if(_busy) throw new InvalidOperationException("Recursive document publication is not allowed.");
            _busy=true;
            try { return plan.Execute(readback,publish,preflight); }
            finally { _busy=false; }
        }
    }
}
