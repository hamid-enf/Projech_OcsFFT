using System;
using System.IO;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryArchiveFixture
    {
        internal static ProjectHistoryArchive EmptyArchive()
        {
            var source=Project(Primitive());
            return new ProjectPublicationJournal(source).ExportArchive(source);
        }
        internal static ProjectHistoryArchive FilledArchive(int count=3,int undo=1)
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            for(int index=0;index<count;index++)
                Apply(journal,workspace,"archive step "+index,.0005).RequireAccepted();
            for(int index=0;index<undo;index++)
                journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            return journal.ExportArchive(workspace.Current);
        }
        internal static JsonObject Object(ProjectHistoryArchive archive=null)
        {
            return JsonNode.Parse((archive??FilledArchive()).ToJson()).AsObject();
        }
        internal static void RefuseRoot(string key,JsonNode value,string detail)
        {
            var root=Object();
            root[key]=value;
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),detail);
        }
        internal static void RefuseEntry(string key,JsonNode value,string detail)
        {
            var root=Object();
            root["entries"][0][key]=value;
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),detail);
        }
        internal static void InDirectory(Action<string> action)
        {
            string path=Path.Combine(Path.GetTempPath(),"ocs-history-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            try { action(path); }
            finally { Directory.Delete(path,true); }
        }
        internal sealed class TrackingReader : StringReader
        {
            internal bool Closed;
            internal int Calls;
            internal TrackingReader(string text):base(text) { }
            public override int Read(char[] buffer,int index,int count)
            {
                Calls++;
                return base.Read(buffer,index,Math.Min(count,7));
            }
            protected override void Dispose(bool disposing)
            {
                Closed=true;
                base.Dispose(disposing);
            }
        }
        internal static void SameArchive(ProjectHistoryArchive actual,ProjectHistoryArchive expected,string detail)
        {
            Check(actual.Cursor==expected.Cursor,detail+" cursor");
            Check(actual.Revision==expected.Revision,detail+" revision");
            Check(actual.CurrentFingerprint==expected.CurrentFingerprint,detail+" current digest");
            Check(actual.Entries.Count==expected.Entries.Count,detail+" entry count");
            Equal(actual.Current(),expected.Current(),detail+" current document");
            for(int index=0;index<actual.Entries.Count;index++)
            {
                Check(actual.Entries[index].Label==expected.Entries[index].Label,detail+" label "+index);
                Check(actual.Entries[index].BeforeFingerprint==expected.Entries[index].BeforeFingerprint,detail+" before "+index);
                Check(actual.Entries[index].AfterFingerprint==expected.Entries[index].AfterFingerprint,detail+" after "+index);
            }
        }
    }
}
