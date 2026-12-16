using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryArchiveIntegrityTests
    {
        public static void Run()
        {
            CurrentChecksumMismatch();
            BeforeChecksumMismatch();
            AfterChecksumMismatch();
            LowercaseDigest();
            ShortDigest();
            LongDigest();
            NonhexDigest();
            NonstringDigest();
            EmptyDocument();
            InvalidDocument();
            DocumentArray();
            NonstringDocument();
            CanonicalDocumentRequired();
            NewlineTamper();
            EmbeddedFieldReorder();
            ValidChecksumInvalidProject();
            UnknownEmbeddedField();
            NoOpEntry();
            BrokenChain();
            ReversedChain();
            WrongCurrent();
            CursorBeyondEntries();
            ZeroCursorEndpoint();
            EndCursorEndpoint();
            MiddleCursorEndpoint();
            DetachedCurrent();
            ReadOnlyEntries();
            PlanEndpointIsolation();
            NullEntrySequence();
            NullEntry();
            NegativeConstructorCursor();
            ExcessConstructorCursor();
            MaximumConstructorRevision();
            TooManyConstructedEntries();
            ConstructorBudget();
            EmptyHighRevision();
            DigestNotAuthentication();
        }
        private static string Hash(string text)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
        private static void ReplaceDocument(JsonObject fields,string name,string hashName,string text)
        {
            fields[name]=text;
            fields[hashName]=Hash(text);
        }
        private static void CurrentChecksumMismatch()
        {
            RefuseRoot("currentSha256",JsonValue.Create(new string('0',64)),"current checksum mismatch refused");
        }
        private static void BeforeChecksumMismatch()
        {
            RefuseEntry("beforeSha256",JsonValue.Create(new string('0',64)),"before checksum mismatch refused");
        }
        private static void AfterChecksumMismatch()
        {
            RefuseEntry("afterSha256",JsonValue.Create(new string('0',64)),"after checksum mismatch refused");
        }
        private static void LowercaseDigest()
        {
            var root=Object();
            root["currentSha256"]=root["currentSha256"].GetValue<string>().ToLowerInvariant();
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"digest requires canonical uppercase hexadecimal");
        }
        private static void ShortDigest()
        {
            RefuseRoot("currentSha256",JsonValue.Create(new string('A',63)),"short checksum refused");
        }
        private static void LongDigest()
        {
            RefuseEntry("beforeSha256",JsonValue.Create(new string('A',65)),"long checksum refused before comparison");
        }
        private static void NonhexDigest()
        {
            RefuseEntry("afterSha256",JsonValue.Create(new string('G',64)),"nonhex checksum refused");
        }
        private static void NonstringDigest()
        {
            RefuseRoot("currentSha256",JsonValue.Create(123),"checksum number not coerced");
        }
        private static void EmptyDocument()
        {
            var root=Object();
            ReplaceDocument(root,"current","currentSha256","");
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"empty document rejected despite matching digest");
        }
        private static void InvalidDocument()
        {
            var root=Object();
            ReplaceDocument(root,"current","currentSha256","{broken");
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"invalid inner JSON rejected despite matching digest");
        }
        private static void DocumentArray()
        {
            var root=Object();
            ReplaceDocument(root,"current","currentSha256","[]");
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"inner array not interpreted as project document");
        }
        private static void NonstringDocument()
        {
            RefuseEntry("before",new JsonObject(),"inner project must be canonical string, not arbitrary nested object");
        }
        private static void CanonicalDocumentRequired()
        {
            var root=Object();
            string text=root["current"].GetValue<string>();
            ReplaceDocument(root,"current","currentSha256"," "+text);
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"noncanonical project whitespace refused even when checksum recomputed");
        }
        private static void NewlineTamper()
        {
            var root=Object();
            string text=root["current"].GetValue<string>();
            root["current"]=text.Replace("\n","\r\n");
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"line-ending tampering detected before canonical reopen");
        }
        private static void EmbeddedFieldReorder()
        {
            var root=Object();
            var project=JsonNode.Parse(root["current"].GetValue<string>()).AsObject();
            var reordered=new JsonObject();
            foreach(var property in project) reordered.Insert(0,property.Key,property.Value?.DeepClone());
            ReplaceDocument(root,"current","currentSha256",reordered.ToJsonString());
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"rehashed but noncanonical inner field ordering refused");
        }
        private static void ValidChecksumInvalidProject()
        {
            var root=Object();
            var project=JsonNode.Parse(root["current"].GetValue<string>());
            project["schemaVersion"]=int.MaxValue;
            ReplaceDocument(root,"current","currentSha256",project.ToJsonString());
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"matching digest cannot authorize invalid project schema");
        }
        private static void UnknownEmbeddedField()
        {
            var root=Object();
            var project=JsonNode.Parse(root["current"].GetValue<string>());
            project["pretendRuntimeAccepted"]=true;
            ReplaceDocument(root,"current","currentSha256",project.ToJsonString());
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"unknown inner acceptance field cannot survive strict canonical comparison");
        }
        private static void NoOpEntry()
        {
            var source=Project(Primitive());
            var noop=new ProjectPublicationPlan("no-op",source,source);
            Reject(()=>new ProjectHistoryArchive(new[] {noop},1,1,source),"no-op cannot become actionable imported undo entry");
        }
        private static void BrokenChain()
        {
            var source=Project(Primitive());
            var first=new ProjectPublicationPlan("first",source,Moved(source,.01));
            var second=new ProjectPublicationPlan("unrelated",Moved(source,.02),Moved(source,.03));
            Reject(()=>new ProjectHistoryArchive(new[] {first,second},2,2,second.After()),"disconnected document chain refused");
        }
        private static void ReversedChain()
        {
            var archive=FilledArchive();
            var entries=new[] {archive.Entries[1],archive.Entries[0]};
            Reject(()=>new ProjectHistoryArchive(entries,2,4,entries[1].After()),"reverse chronological entries not silently reordered");
        }
        private static void WrongCurrent()
        {
            var archive=FilledArchive();
            Reject(()=>new ProjectHistoryArchive(archive.Entries,archive.Cursor,archive.Revision,Project(Primitive())),"archive current must equal cursor document, not arbitrary graph-compatible project");
        }
        private static void CursorBeyondEntries()
        {
            RefuseRoot("cursor",JsonValue.Create(4),"cursor within global bound but beyond actual chain refused");
        }
        private static void ZeroCursorEndpoint()
        {
            var archive=FilledArchive(3,3);
            var read=ProjectHistoryArchive.FromJson(archive.ToJson());
            Check(read.Cursor==0&&read.RedoCount==3,"zero cursor valid for completely undone history");
            Equal(read.Current(),read.Entries[0].Before(),"zero cursor matches oldest retained before endpoint");
        }
        private static void EndCursorEndpoint()
        {
            var archive=FilledArchive(3,0);
            Equal(archive.Current(),archive.Entries[2].After(),"end cursor matches last after endpoint");
            Check(archive.RedoCount==0,"end cursor has no pending redo entries");
        }
        private static void MiddleCursorEndpoint()
        {
            var archive=FilledArchive(4,2);
            Equal(archive.Current(),archive.Entries[1].After(),"middle cursor matches prior accepted endpoint");
            Equal(archive.Current(),archive.Entries[2].Before(),"middle cursor also matches next redo precondition");
        }
        private static void DetachedCurrent()
        {
            var archive=FilledArchive();
            string fingerprint=archive.CurrentFingerprint;
            var copy=archive.Current();
            copy.Title="caller mutation";
            Check(archive.CurrentFingerprint==fingerprint&&archive.Current().Title!="caller mutation","archive current getter returns detached document");
        }
        private static void ReadOnlyEntries()
        {
            var archive=FilledArchive();
            var list=(IList<ProjectPublicationPlan>)archive.Entries;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list.Clear(),"archive entries cannot be cleared");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list[0]=list[1],"archive entry order cannot be changed");
        }
        private static void PlanEndpointIsolation()
        {
            var archive=FilledArchive();
            string before=archive.Entries[0].BeforeFingerprint;
            archive.Entries[0].Before().Title="changed caller endpoint";
            Check(archive.Entries[0].BeforeFingerprint==before,"archive plans retain private endpoints despite returned document mutation");
        }
        private static void NullEntrySequence()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new ProjectHistoryArchive(null,0,0,Project(Primitive())),"null archive sequence refused");
        }
        private static void NullEntry()
        {
            Reject(()=>new ProjectHistoryArchive(new ProjectPublicationPlan[] {null},0,0,Project(Primitive())),"null archive plan refused before cursor processing");
        }
        private static void NegativeConstructorCursor()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),-1,0,Project(Primitive())),"negative constructed archive cursor refused");
        }
        private static void ExcessConstructorCursor()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),1,0,Project(Primitive())),"constructed cursor cannot exceed entry count");
        }
        private static void MaximumConstructorRevision()
        {
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),0,long.MaxValue,Project(Primitive())),"exhausted imported revision refused before use");
        }
        private static void TooManyConstructedEntries()
        {
            var source=Project(Primitive());
            int produced=0;
            IEnumerable<ProjectPublicationPlan> Produce()
            {
                for(int index=0;index<1000;index++)
                {
                    produced++;
                    var next=Moved(source,.0001);
                    yield return new ProjectPublicationPlan("step",source,next);
                    source=next;
                }
            }
            Reject(()=>new ProjectHistoryArchive(Produce(),0,1000,Project(Primitive())),"archive constructor bounds lazy producer");
            Check(produced==49,"entry producer stops at first excess record");
        }
        private static void ConstructorBudget()
        {
            var source=Project(Primitive());
            source.Title=new string('x',180000);
            var plans=new List<ProjectPublicationPlan>();
            var current=source;
            for(int index=0;index<25;index++)
            {
                var next=Moved(current,.0001);
                plans.Add(new ProjectPublicationPlan("large step",current,next));
                current=next;
            }
            Reject(()=>new ProjectHistoryArchive(plans,25,25,current),"archive cannot bypass journal retained character budget");
        }
        private static void EmptyHighRevision()
        {
            var source=Project(Primitive());
            var archive=new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),0,100,source);
            Check(archive.Revision==100&&archive.Entries.Count==0,"post-reset empty history may retain nonzero accepted generation");
        }
        private static void DigestNotAuthentication()
        {
            var root=Object(EmptyArchive());
            var source=EmptyArchive().Current();
            source.Title="different valid project";
            ReplaceDocument(root,"current","currentSha256",ProjectPublicationPlan.Encode(source));
            var parsed=ProjectHistoryArchive.FromJson(root.ToJsonString());
            Check(parsed.Current().Title==source.Title,"recomputed checksums of canonical documents are valid integrity, not author authentication");
            Check(!parsed.MatchesCurrent(Project(Primitive())),"independent authoritative match still prevents importing altered archive into original workspace");
        }
    }
}
