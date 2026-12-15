using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentedSupportPersistenceTests
    {
        public static void Run()
        {
            AbsentSupport();
            ClosedSupport();
            OpenLower();
            OpenUpper();
            ExplicitUnbounded();
            ForeignLabels();
            SourceIsolation();
            ReopenedIsolation();
            FixturePreservation();
            PackagePreservation();
            PinPreservation();
            LegacyRead();
            LegacyAbsent();
            LegacyHalfPair();
            ConflictingLower();
            ConflictingUpper();
            MissingQuantity();
            MissingMinimum();
            UnknownSupportField();
            UnsupportedNominal();
            SupportOutsideNominal();
            AllFamiliesNoOp();
        }
        private static InstrumentedExperiment Supported(double? lo,double? hi,string quantity=null,string unit=null)
        {
            var experiment=Experiment();
            var selected=Selected(experiment);
            selected.Validity=new ValidityRange(quantity??selected.Name,unit??selected.Unit,lo,hi);
            return Experiment(selected);
        }
        private static InstrumentedExperiment Open(bool lower)
        {
            var original=Experiment();
            var selected=Selected(original);
            var rule=original.Model.Rules.Single(r=>r.Key==selected.Name);
            return Supported(lower?null:rule.Minimum,lower?rule.Maximum:null);
        }
        private static InstrumentedExperiment Read(InstrumentedExperiment source) => InstrumentedJson.Read(InstrumentedJson.Write(source));
        private static JsonObject Record(InstrumentedExperiment source) => Object(InstrumentedJson.Write(source));
        private static JsonObject Input(JsonObject record) => record["model"].AsArray()[0].AsObject();
        private static void AbsentSupport()
        {
            var source=Experiment();
            var copy=Read(source);
            Check(Selected(copy).Validity==null,"instrumented absent support remains absent");
            Check(Selected(copy).FrequencyValidity==null,"instrumented scalar copy cannot invent frequency support");
            Check(InstrumentedJson.Write(copy)==InstrumentedJson.Write(source),"unrestricted instrumented canonical record unchanged");
            Check(copy.Model.Export().Count==source.Model.Export().Count,"unrestricted model input inventory retained");
        }
        private static void ClosedSupport()
        {
            var original=Experiment();
            var selected=Selected(original);
            var rule=original.Model.Rules.Single(r=>r.Key==selected.Name);
            var source=Supported(rule.Minimum,rule.Maximum);
            var copy=Read(source);
            Range(Selected(copy).Validity,Selected(source).Validity,"instrumented closed support");
            Check(InstrumentedJson.Write(copy)==InstrumentedJson.Write(source),"bounded instrumented support serializes deterministically");
        }
        private static void OpenLower()
        {
            var source=Open(true);
            var copy=Read(source);
            Check(!Selected(copy).Validity.Min.HasValue,"instrumented open lower survives strict JSON");
            Check(Selected(copy).Validity.Max==Selected(source).Validity.Max,"instrumented open lower retains upper");
            Check(Selected(copy).Validity.Unit==Selected(source).Unit,"instrumented open lower dimension retained");
            Check(InstrumentedJson.Write(copy)==InstrumentedJson.Write(source),"instrumented open lower canonical roundtrip");
        }
        private static void OpenUpper()
        {
            var source=Open(false);
            var copy=Read(source);
            Check(Selected(copy).Validity.Min==Selected(source).Validity.Min,"instrumented open upper retains lower");
            Check(!Selected(copy).Validity.Max.HasValue,"instrumented open upper survives strict JSON");
            Check(Selected(copy).Validity.Quantity==Selected(source).Name,"instrumented open upper quantity retained");
            Check(InstrumentedJson.Write(copy)==InstrumentedJson.Write(source),"instrumented open upper canonical roundtrip");
        }
        private static void ExplicitUnbounded()
        {
            var source=Supported(null,null);
            var copy=Read(source);
            Check(Selected(copy).Validity!=null,"instrumented explicit unbounded support not dropped");
            Check(!Selected(copy).Validity.Min.HasValue,"instrumented explicit unbounded lower retained");
            Check(!Selected(copy).Validity.Max.HasValue,"instrumented explicit unbounded upper retained");
            Check(InstrumentedJson.Write(copy)!=InstrumentedJson.Write(Experiment()),"instrumented unbounded support distinct from missing support");
        }
        private static void ForeignLabels()
        {
            var selected=Selected(Experiment());
            var source=Supported(selected.Typ-1,selected.Typ+1,"ambient support annotation","C");
            var copy=Read(source);
            Check(Selected(source).Validity.Quantity=="ambient support annotation","instrumented input clone retains source support quantity");
            Check(Selected(copy).Validity.Quantity=="ambient support annotation","instrumented JSON retains support quantity");
            Check(Selected(copy).Validity.Unit=="C","instrumented JSON retains support dimension");
            Check(Selected(copy).Unit==selected.Unit,"foreign support cannot relabel model coefficient dimension");
        }
        private static void SourceIsolation()
        {
            var original=Experiment();
            var selected=Selected(original);
            selected.ValidWithin(null,null);
            var supported=Experiment(selected);
            selected.Validity=null;
            Check(Selected(supported).Validity!=null,"instrumented construction captures caller support independently");
            Check(Selected(original).Validity==null,"reconstruction cannot mutate original experiment");
            Check(Selected(supported).Typ==Selected(original).Typ,"support reconstruction cannot change coefficient value");
        }
        private static void ReopenedIsolation()
        {
            var source=Supported(null,null);
            var copy=Read(source);
            var exported=Selected(copy);
            exported.Validity=null;
            Check(Selected(copy).Validity!=null,"reopened export cannot mutate private model support");
            Check(Selected(source).Validity!=null,"reopened export cannot mutate source model support");
            Check(!ReferenceEquals(Selected(copy),Selected(source)),"separate model exports independently owned");
        }
        private static void FixturePreservation()
        {
            var source=Supported(null,null);
            var copy=Read(source);
            var a=source.Fixture.Export();
            var b=copy.Fixture.Export();
            Check(a.Count==b.Count,"support extension retains fixture inventory count");
            for(int i=0;i<a.Count;i++)
                Same(a[i],b[i],"support extension retains exact fixture parameter and evidence");
            Check(copy.Id==source.Id,"support extension retains experiment identity");
            Check(copy.Family==source.Family,"support extension retains instrumented family");
        }
        private static void PackagePreservation()
        {
            var source=Supported(null,null);
            var copy=Read(source);
            Check(copy.Package.Id==source.Package.Id,"support persistence retains package identity");
            Check(copy.Package.Length==source.Package.Length,"support persistence retains package length");
            Check(copy.Package.Width==source.Package.Width,"support persistence retains package width");
            Check(copy.Package.Height==source.Package.Height,"support persistence retains package height");
            Check(copy.Package.BodyMaterial==source.Package.BodyMaterial,"support persistence retains body material");
            Check(copy.Package.LeadMaterial==source.Package.LeadMaterial,"support persistence retains lead material");
            Check(copy.Package.Evidence.Reference==source.Package.Evidence.Reference,"support persistence retains independent package evidence");
        }
        private static void PinPreservation()
        {
            var source=Supported(null,null);
            var copy=Read(source);
            Check(copy.Package.Pins.Count==source.Package.Pins.Count,"support extension retains physical pin count");
            for(int i=0;i<source.Package.Pins.Count;i++)
            {
                var a=source.Package.Pins[i];
                var b=copy.Package.Pins[i];
                Check(a.Id==b.Id,"support extension retains pin label");
                Check(a.Number==b.Number,"support extension retains pin number");
                Check(a.X==b.X&&a.Y==b.Y&&a.Z==b.Z,"support extension retains pin body anchor");
                Check(a.EndX==b.EndX&&a.EndY==b.EndY&&a.EndZ==b.EndZ,"support extension retains actual terminal end");
            }
        }
        private static void LegacyRead()
        {
            var source=Experiment();
            var selected=Selected(source);
            var rule=source.Model.Rules.Single(r=>r.Key==selected.Name);
            var record=Record(Supported(rule.Minimum,rule.Maximum));
            Check(Input(record).Remove("validitySupport"),"fixture removes instrumented extension");
            var copy=InstrumentedJson.Read(record.ToJsonString());
            Check(Selected(copy).Validity.Min==rule.Minimum,"old instrumented lower retained");
            Check(Selected(copy).Validity.Max==rule.Maximum,"old instrumented upper retained");
            Check(Selected(copy).Validity.Quantity==selected.Name,"old instrumented quantity remains coefficient name");
        }
        private static void LegacyAbsent()
        {
            var record=Record(Experiment());
            Input(record).Remove("validitySupport");
            var copy=InstrumentedJson.Read(record.ToJsonString());
            Check(Selected(copy).Validity==null,"old instrumented null pair remains absence");
            Check(Selected(copy).Typ==Selected(Experiment()).Typ,"old null pair cannot change nominal");
        }
        private static void LegacyHalfPair()
        {
            var record=Record(Open(true));
            Input(record).Remove("validitySupport");
            Reject(()=>InstrumentedJson.Read(record.ToJsonString()),"old instrumented one-sided pair remains refused without explicit marker");
            Check(!Input(record).ContainsKey("validitySupport"),"legacy refusal cannot fabricate missing marker");
        }
        private static void ConflictingLower()
        {
            var record=Record(Supported(null,null));
            Input(record)["validityMinimum"]=0.0;
            Reject(()=>InstrumentedJson.Read(record.ToJsonString()),"instrumented conflicting explicit/legacy lower refused");
            Check(Input(record)["validityMinimum"].GetValue<double>()==0,"conflict refusal leaves source JSON node untouched");
        }
        private static void ConflictingUpper()
        {
            var record=Record(Supported(null,null));
            Input(record)["validityMaximum"]=100.0;
            Reject(()=>InstrumentedJson.Read(record.ToJsonString()),"instrumented conflicting explicit/legacy upper refused");
            Check(Input(record)["validityMaximum"].GetValue<double>()==100,"conflict refusal cannot repair caller JSON silently");
        }
        private static void MissingQuantity()
        {
            var record=Record(Supported(null,null));
            Input(record)["validitySupport"].AsObject().Remove("quantity");
            Reject(()=>InstrumentedJson.Read(record.ToJsonString()),"instrumented extension requires explicit quantity");
            Check(!Input(record)["validitySupport"].AsObject().ContainsKey("quantity"),"reader cannot infer missing explicit quantity");
        }
        private static void MissingMinimum()
        {
            var record=Record(Supported(null,null));
            Input(record)["validitySupport"].AsObject().Remove("minimum");
            Reject(()=>InstrumentedJson.Read(record.ToJsonString()),"explicit null lower must be present not omitted");
            Check(!Input(record)["validitySupport"].AsObject().ContainsKey("minimum"),"reader cannot silently infer omitted explicit lower");
        }
        private static void UnknownSupportField()
        {
            var record=Record(Supported(null,null));
            Input(record)["validitySupport"]["frequency"]=1000;
            Reject(()=>InstrumentedJson.Read(record.ToJsonString()),"instrumented scalar support cannot acquire an unknown frequency claim");
            Check(Input(record)["validitySupport"]["frequency"].GetValue<int>()==1000,"unknown-property refusal does not strip user JSON");
        }
        private static void UnsupportedNominal()
        {
            var source=Experiment();
            var record=Record(source);
            var selected=Selected(source);
            var rule=source.Model.Rules.Single(r=>r.Key==selected.Name);
            Input(record)["value"]=rule.Maximum+Math.Max(1,Math.Abs(rule.Maximum));
            Reject(()=>InstrumentedJson.Read(record.ToJsonString()),"support metadata extension cannot bypass existing model rule maximum");
            Check(Selected(source).Typ==selected.Typ,"unsupported import cannot mutate original experiment");
        }
        private static void SupportOutsideNominal()
        {
            var source=Experiment();
            var selected=Selected(source);
            selected.ValidWithin(selected.Typ+1,selected.Typ+2);
            Reject(()=>Experiment(selected),"retaining support labels cannot admit a nominal outside its retained support");
            Check(Selected(source).Validity==null,"unsupported reconstruction cannot mutate source support");
        }
        private static void AllFamiliesNoOp()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var source=InstrumentedExperiment.Educational(family);
                var text=InstrumentedJson.Write(source);
                var copy=InstrumentedJson.Read(text);
                Check(copy.Family==family,"all existing instrumented family identities survive codec repair");
                Check(copy.Id==source.Id,"all existing experiment stable ids retained");
                Check(copy.Model.Export().Count==source.Model.Export().Count,"all existing model input inventories retained");
                Check(copy.Fixture.Export().Count==source.Fixture.Export().Count,"all existing fixture inventories retained");
                Check(InstrumentedJson.Write(copy)==text,"all existing unmodified family records remain canonical");
            }
        }
    }
}
