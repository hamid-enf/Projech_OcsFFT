using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryArchiveBoundaryTests
    {
        public static void Run()
        {
            FileByteBudget();
            Utf16NotAutodetected();
            ReaderIOException();
            ReaderArgumentFailure();
            NestedEnvelopeDepth();
            BooleanVersion();
            BooleanCursor();
            BooleanRevision();
            ExponentVersion();
            NullBeforeDigest();
            NullAfterDigest();
            MissingCurrentDigest();
            RawControlCharacter();
            EmptyEntryObject();
            EntryArrayInsteadOfObject();
            EmptyChainNonzeroCursor();
            ZeroRevisionWithEntry();
            PositiveGenerationEmptyChain();
            ConstructorSequenceCopied();
            ConstructorSourceCopied();
            SourceTitleNotLeakedIntoReviewCsv();
            StateValueNotLeakedIntoReviewCsv();
            FailedReadKeepsArchiveObject();
            ArchiveNotAProjectFile();
            ProjectNotAnArchive();
            RetainedStorageAccounting();
        }
        private static void FileByteBudget()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"sparse-oversized");
                using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                    stream.SetLength(ProjectHistoryFile.MaximumFileBytes+1);
                Reject(()=>ProjectHistoryFile.Read(path),"oversized file refused before text buffering or JSON parse");
                Check(new FileInfo(path).Length==ProjectHistoryFile.MaximumFileBytes+1,"refused read does not truncate oversize source");
            });
        }
        private static void Utf16NotAutodetected()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"utf16");
                File.WriteAllBytes(path,Encoding.Unicode.GetBytes(EmptyArchive().ToJson()));
                Reject(()=>ProjectHistoryFile.Read(path),"UTF16 bytes not automatically reinterpreted as supported UTF8 archive");
            });
        }
        private sealed class FailingReader : TextReader
        {
            internal bool Disposed;
            private readonly Exception _error;
            internal FailingReader(Exception error) { _error=error; }
            public override int Read(char[] buffer,int index,int count) { throw _error; }
            protected override void Dispose(bool disposing) { Disposed=true; base.Dispose(disposing); }
        }
        private static void ReaderIOException()
        {
            var reader=new FailingReader(new IOException("source failed"));
            SelfTestHost.CheckThrows<IOException>(()=>ProjectHistoryFile.Read(reader),"read IO error is not interpreted as empty history");
            Check(!reader.Disposed,"failed caller-owned reader remains caller-owned");
        }
        private static void ReaderArgumentFailure()
        {
            var reader=new FailingReader(new InvalidOperationException("source unavailable"));
            Invalid(()=>ProjectHistoryFile.Read(reader),"reader failure propagates without synthetic archive");
            Check(!reader.Disposed,"non-IO read failure does not dispose caller resource");
        }
        private static void NestedEnvelopeDepth()
        {
            string deep=new string('[',20)+"0"+new string(']',20);
            Reject(()=>ProjectHistoryArchive.FromJson(deep),"archive parser has explicit JSON nesting budget");
        }
        private static void BooleanVersion()
        {
            RefuseRoot("version",JsonValue.Create(true),"boolean version not accepted as integer one");
        }
        private static void BooleanCursor()
        {
            RefuseRoot("cursor",JsonValue.Create(false),"boolean cursor not accepted as integer zero");
        }
        private static void BooleanRevision()
        {
            RefuseRoot("revision",JsonValue.Create(true),"boolean revision not coerced");
        }
        private static void ExponentVersion()
        {
            RefuseRoot("version",JsonNode.Parse("1e0"),"archive integer fields require exact integral JSON representation");
        }
        private static void NullBeforeDigest()
        {
            RefuseEntry("beforeSha256",null,"null original checksum cannot disable integrity validation");
        }
        private static void NullAfterDigest()
        {
            RefuseEntry("afterSha256",null,"null target checksum cannot disable integrity validation");
        }
        private static void MissingCurrentDigest()
        {
            var root=Object();
            root.Remove("currentSha256");
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"current digest required even if current equals an entry endpoint");
        }
        private static void RawControlCharacter()
        {
            string text=EmptyArchive().ToJson();
            int index=text.IndexOf("ocsfft.document-history",StringComparison.Ordinal);
            Reject(()=>ProjectHistoryArchive.FromJson(text.Insert(index,"\u0001")),"unescaped envelope control character refused");
        }
        private static void EmptyEntryObject()
        {
            var root=Object();
            root["entries"][0]=new JsonObject();
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"empty entry cannot invent default publication endpoints");
        }
        private static void EntryArrayInsteadOfObject()
        {
            var root=Object();
            root["entries"][0]=new JsonArray();
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"entry tuple not silently treated as versioned object");
        }
        private static void EmptyChainNonzeroCursor()
        {
            var root=Object(EmptyArchive());
            root["cursor"]=1;
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"empty archive cannot have nonzero cursor");
        }
        private static void ZeroRevisionWithEntry()
        {
            var source=Project(Primitive());
            var plan=new ProjectPublicationPlan("edit",source,Moved(source));
            Reject(()=>new ProjectHistoryArchive(new[] {plan},0,0,source),"undone entry still requires prior accepted generation");
        }
        private static void PositiveGenerationEmptyChain()
        {
            var source=Project(Primitive());
            var archive=new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),0,7,source);
            SameArchive(ProjectHistoryArchive.FromJson(archive.ToJson()),archive,"empty reset generation roundtrip");
        }
        private static void ConstructorSequenceCopied()
        {
            var source=Project(Primitive());
            var plan=new ProjectPublicationPlan("edit",source,Moved(source));
            var list=new List<ProjectPublicationPlan> {plan};
            var archive=new ProjectHistoryArchive(list,1,1,plan.After());
            list.Clear();
            Check(archive.Entries.Count==1,"archive constructor copies caller sequence rather than retaining mutable list");
        }
        private static void ConstructorSourceCopied()
        {
            var source=Project(Primitive());
            var archive=new ProjectHistoryArchive(Array.Empty<ProjectPublicationPlan>(),0,0,source);
            string text=archive.ToJson();
            source.Title="new caller source";
            Check(archive.ToJson()==text,"empty archive privately freezes current baseline even without any entry endpoints");
        }
        private static void SourceTitleNotLeakedIntoReviewCsv()
        {
            var source=Project(Primitive());
            source.Title="sensitive-internal-project-title";
            var plan=new ProjectPublicationPlan("move",source,Moved(source));
            var archive=new ProjectHistoryArchive(new[] {plan},1,1,plan.After());
            string csv=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo).StepCsv();
            Check(!csv.Contains(source.Title),"review CSV exports digests and section names, not unrelated full document title");
        }
        private static void StateValueNotLeakedIntoReviewCsv()
        {
            var source=Project(Primitive());
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("sensitive.state.variable"),.123456789);
            var plan=new ProjectPublicationPlan("move",source,Moved(source));
            var archive=new ProjectHistoryArchive(new[] {plan},1,1,plan.After());
            string csv=ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo).StepCsv();
            Check(!csv.Contains("sensitive.state.variable")&&!csv.Contains("0.123456789"),"path summary CSV does not serialize raw saved-state records");
        }
        private static void FailedReadKeepsArchiveObject()
        {
            var original=FilledArchive();
            string text=original.ToJson();
            Reject(()=>ProjectHistoryArchive.FromJson(text.Substring(0,text.Length/2)),"partial replacement archive refused");
            Check(original.ToJson()==text,"failed parse cannot mutate previously held immutable archive");
        }
        private static void ArchiveNotAProjectFile()
        {
            string archive=EmptyArchive().ToJson();
            var project=LabProject.FromJson(archive);
            Check(!project.Ok,"history envelope cannot silently load as an ordinary lab project");
        }
        private static void ProjectNotAnArchive()
        {
            string project=Project(Primitive()).ToJson();
            Reject(()=>ProjectHistoryArchive.FromJson(project),"ordinary project JSON cannot silently load as a history archive");
        }
        private static void RetainedStorageAccounting()
        {
            var archive=FilledArchive();
            long expected=0;
            foreach(var plan in archive.Entries) expected+=plan.RetainedCharacters;
            Check(archive.RetainedCharacters==expected,"archive retained-character reporting counts exact stored endpoint pairs");
            Check(archive.RetainedCharacters<=ProjectPublicationJournal.MaximumRetainedCharacters,"archive reports bounded timeline storage rather than total process working set");
        }
    }
}
