using System;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryArchiveEnvelopeTests
    {
        public static void Run()
        {
            EmptyRoundTrip();
            FilledRoundTrip();
            DeterministicEncoding();
            NullEnvelope();
            EmptyEnvelope();
            WhitespaceEnvelope();
            TruncatedEnvelope();
            TrailingGarbage();
            TrailingComma();
            CommentsRefused();
            ArrayRoot();
            NullRoot();
            ScalarRoot();
            MissingEveryRootField();
            NullEveryRootField();
            UnknownRootField();
            CaseChangedRootField();
            DuplicateRootField();
            WrongFormat();
            LongFormat();
            WrongVersion();
            FractionVersion();
            StringVersion();
            OverflowVersion();
            NegativeCursor();
            ExcessCursor();
            FractionCursor();
            StringCursor();
            NegativeRevision();
            MaximumRevision();
            FractionRevision();
            StringRevision();
            LowRevision();
            EntriesObject();
            EntriesString();
            EntriesNullMember();
            ExcessEntries();
            MissingEveryEntryField();
            UnknownEntryField();
            DuplicateEntryField();
            EmptyLabel();
            WhitespaceLabel();
            LongLabel();
            NonstringLabel();
            NullLabel();
            MaximumLabel();
            UnicodeLabel();
            EscapedLabel();
            ReorderedFields();
            ScopeDescription();
        }
        private static void EmptyRoundTrip()
        {
            var archive=EmptyArchive();
            SameArchive(ProjectHistoryArchive.FromJson(archive.ToJson()),archive,"empty archive roundtrip");
            Check(archive.UndoCount==0&&archive.RedoCount==0,"empty archive has no replay records");
        }
        private static void FilledRoundTrip()
        {
            var archive=FilledArchive();
            SameArchive(ProjectHistoryArchive.FromJson(archive.ToJson()),archive,"filled archive roundtrip");
            Check(archive.UndoCount==2&&archive.RedoCount==1,"middle cursor survives roundtrip");
        }
        private static void DeterministicEncoding()
        {
            var archive=FilledArchive();
            string text=archive.ToJson();
            Check(text==archive.ToJson(),"archive serialization deterministic without timestamps or random IDs");
            Check(ProjectHistoryArchive.FromJson(text).ToJson()==text,"canonical envelope stable after parse");
        }
        private static void NullEnvelope()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectHistoryArchive.FromJson(null),"null archive text refused");
        }
        private static void EmptyEnvelope()
        {
            Reject(()=>ProjectHistoryArchive.FromJson(""),"empty archive text refused");
        }
        private static void WhitespaceEnvelope()
        {
            Reject(()=>ProjectHistoryArchive.FromJson(" \n\t"),"whitespace is not archive");
        }
        private static void TruncatedEnvelope()
        {
            string text=FilledArchive().ToJson();
            Reject(()=>ProjectHistoryArchive.FromJson(text.Substring(0,text.Length-1)),"truncated envelope refused");
        }
        private static void TrailingGarbage()
        {
            Reject(()=>ProjectHistoryArchive.FromJson(EmptyArchive().ToJson()+"{}"),"second JSON root refused");
        }
        private static void TrailingComma()
        {
            string text=EmptyArchive().ToJson();
            int index=text.LastIndexOf('}');
            Reject(()=>ProjectHistoryArchive.FromJson(text.Insert(index,",")),"trailing root comma refused");
        }
        private static void CommentsRefused()
        {
            Reject(()=>ProjectHistoryArchive.FromJson("/*archive*/"+EmptyArchive().ToJson()),"archive comments not silently stripped");
        }
        private static void ArrayRoot()
        {
            Reject(()=>ProjectHistoryArchive.FromJson("[]"),"array root cannot masquerade as archive");
        }
        private static void NullRoot()
        {
            Reject(()=>ProjectHistoryArchive.FromJson("null"),"null root cannot masquerade as archive");
        }
        private static void ScalarRoot()
        {
            Reject(()=>ProjectHistoryArchive.FromJson("42"),"number root cannot masquerade as archive");
        }
        private static void MissingEveryRootField()
        {
            string[] keys={"format","version","revision","cursor","current","currentSha256","entries"};
            foreach(string key in keys)
            {
                var root=Object();
                root.Remove(key);
                Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"missing root field "+key);
            }
        }
        private static void NullEveryRootField()
        {
            string[] keys={"format","version","revision","cursor","current","currentSha256","entries"};
            foreach(string key in keys) RefuseRoot(key,null,"null required root field "+key);
        }
        private static void UnknownRootField()
        {
            RefuseRoot("solverAccepted",JsonValue.Create(true),"unknown acceptance claim refused");
        }
        private static void CaseChangedRootField()
        {
            var root=Object();
            root["Version"]=root["version"].DeepClone();
            root.Remove("version");
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"field names case-sensitive");
        }
        private static void DuplicateRootField()
        {
            string text=EmptyArchive().ToJson();
            Reject(()=>ProjectHistoryArchive.FromJson(text.Insert(1,"\"version\":1,")),"duplicate root version refused even when equal");
        }
        private static void WrongFormat()
        {
            RefuseRoot("format",JsonValue.Create("ocsfft.project"),"ordinary project not interpreted as history");
        }
        private static void LongFormat()
        {
            RefuseRoot("format",JsonValue.Create(new string('x',65)),"format string bounded");
        }
        private static void WrongVersion()
        {
            RefuseRoot("version",JsonValue.Create(2),"future archive version requires explicit migration");
        }
        private static void FractionVersion()
        {
            RefuseRoot("version",JsonValue.Create(1.5),"fraction version not truncated");
        }
        private static void StringVersion()
        {
            RefuseRoot("version",JsonValue.Create("1"),"string version not coerced");
        }
        private static void OverflowVersion()
        {
            RefuseRoot("version",JsonNode.Parse("9223372036854775808"),"overflowing integer version refused");
        }
        private static void NegativeCursor()
        {
            RefuseRoot("cursor",JsonValue.Create(-1),"negative archive cursor refused");
        }
        private static void ExcessCursor()
        {
            RefuseRoot("cursor",JsonValue.Create(49),"archive cursor bounded independently of array");
        }
        private static void FractionCursor()
        {
            RefuseRoot("cursor",JsonValue.Create(1.25),"fraction cursor refused");
        }
        private static void StringCursor()
        {
            RefuseRoot("cursor",JsonValue.Create("1"),"cursor string not coerced");
        }
        private static void NegativeRevision()
        {
            RefuseRoot("revision",JsonValue.Create(-1),"negative revision refused");
        }
        private static void MaximumRevision()
        {
            RefuseRoot("revision",JsonValue.Create(long.MaxValue),"archive revision must leave room for acknowledgement");
        }
        private static void FractionRevision()
        {
            RefuseRoot("revision",JsonValue.Create(2.5),"fraction revision refused");
        }
        private static void StringRevision()
        {
            RefuseRoot("revision",JsonValue.Create("4"),"revision string not coerced");
        }
        private static void LowRevision()
        {
            RefuseRoot("revision",JsonValue.Create(0),"revision cannot precede accepted retained entries");
        }
        private static void EntriesObject()
        {
            RefuseRoot("entries",new JsonObject(),"entry array cannot be replaced with object");
        }
        private static void EntriesString()
        {
            RefuseRoot("entries",JsonValue.Create("[]"),"entry array cannot be a serialized array string");
        }
        private static void EntriesNullMember()
        {
            var root=Object();
            root["entries"][0]=null;
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"null archive entry refused");
        }
        private static void ExcessEntries()
        {
            var root=Object();
            var array=root["entries"].AsArray();
            var first=array[0].DeepClone();
            while(array.Count<49) array.Add(first.DeepClone());
            Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"entry array bounded before document reconstruction");
        }
        private static void MissingEveryEntryField()
        {
            string[] keys={"label","before","after","beforeSha256","afterSha256"};
            foreach(string key in keys)
            {
                var root=Object();
                root["entries"][0].AsObject().Remove(key);
                Reject(()=>ProjectHistoryArchive.FromJson(root.ToJsonString()),"missing entry field "+key);
            }
        }
        private static void UnknownEntryField()
        {
            RefuseEntry("acceptedSolver",JsonValue.Create(true),"entry cannot smuggle solver acceptance claim");
        }
        private static void DuplicateEntryField()
        {
            string text=FilledArchive().ToJson();
            int start=text.IndexOf("\"label\"",StringComparison.Ordinal);
            string altered=text.Insert(start,"\"label\":\"duplicate\",");
            Reject(()=>ProjectHistoryArchive.FromJson(altered),"duplicate entry label refused");
        }
        private static void EmptyLabel()
        {
            RefuseEntry("label",JsonValue.Create(""),"empty entry label refused");
        }
        private static void WhitespaceLabel()
        {
            RefuseEntry("label",JsonValue.Create(" \t"),"whitespace entry label refused");
        }
        private static void LongLabel()
        {
            RefuseEntry("label",JsonValue.Create(new string('x',301)),"entry label bounded at 300");
        }
        private static void NonstringLabel()
        {
            RefuseEntry("label",JsonValue.Create(12),"numeric label not coerced");
        }
        private static void NullLabel()
        {
            RefuseEntry("label",null,"null entry label refused");
        }
        private static void MaximumLabel()
        {
            var root=Object();
            root["entries"][0]["label"]=new string('x',300);
            var read=ProjectHistoryArchive.FromJson(root.ToJsonString());
            Check(read.Entries[0].Label.Length==300,"maximum supported label preserved");
        }
        private static void UnicodeLabel()
        {
            var root=Object();
            root["entries"][0]["label"]="نصب قطعه Ω";
            var read=ProjectHistoryArchive.FromJson(root.ToJsonString());
            Check(read.Entries[0].Label=="نصب قطعه Ω","Unicode label roundtrip exact");
        }
        private static void EscapedLabel()
        {
            var root=Object();
            string label="move \"part\"\nnext\\step";
            root["entries"][0]["label"]=label;
            var read=ProjectHistoryArchive.FromJson(root.ToJsonString());
            Check(read.Entries[0].Label==label,"escaped label data preserved, not interpreted as envelope");
        }
        private static void ReorderedFields()
        {
            var root=Object();
            var reordered=new JsonObject();
            foreach(var pair in root) reordered.Insert(0,pair.Key,pair.Value.DeepClone());
            SameArchive(ProjectHistoryArchive.FromJson(reordered.ToJsonString()),ProjectHistoryArchive.FromJson(root.ToJsonString()),"reordered root fields");
        }
        private static void ScopeDescription()
        {
            string description=FilledArchive().Describe();
            Check(description.Contains("Checksums are not signatures"),"archive does not claim author authentication");
            Check(description.Contains("full project documents"),"archive warns about sensitive full-document contents");
            Check(description.Contains("No solver trajectory"),"archive explicitly excludes solver replay");
        }
    }
}
