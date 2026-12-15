using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PrimitiveSupportPersistenceTests
    {
        public static void Run()
        {
            NoSupport();
            ClosedSupport();
            OpenLowerSupport();
            OpenUpperSupport();
            ExplicitUnbounded();
            ForeignSupport();
            SingletonSupport();
            ConstructorIsolation();
            ReopenedIsolation();
            BodyRetained();
            TerminalsRetained();
            DrivesRetained();
            LegacyClosed();
            LegacyAbsent();
            LegacyHalfPair();
            ConflictingLower();
            ConflictingUpper();
            MissingExtensionMember();
            UnknownExtensionMember();
            RestrictedEditor();
            NoOpEditor();
            NoOpDraft();
            SimpleEdit();
            OtherPrimitiveUnits();
        }
        private static AssemblyComponent Supported(double? minimum,double? maximum,string quantity="coefficient",string unit="ohm")
        {
            var value=P();
            value.Validity=new ValidityRange(quantity,unit,minimum,maximum);
            return Primitive(parameter:value);
        }
        private static JsonObject Record(AssemblyComponent component) => Object(Text(component));
        private static JsonObject Value(JsonObject record) => record["value"].AsObject();
        private static void NoSupport()
        {
            var source=Primitive();
            var copy=Reopen(source);
            Check(copy.Value.Validity==null,"primitive without support does not gain an unbounded claim");
            Check(copy.Value.FrequencyValidity==null,"primitive scalar roundtrip cannot gain frequency support");
            Same(copy.Value,source.Value,"primitive without support retains full parameter");
            Check(Text(copy)==Text(source),"primitive absent support canonical roundtrip");
        }
        private static void ClosedSupport()
        {
            var source=Supported(0,100);
            var copy=Reopen(source);
            Range(copy.Value.Validity,source.Value.Validity,"primitive closed support roundtrip");
            Check(copy.Value.Validity.Contains(10),"primitive closed support still contains nominal");
            Check(!copy.Value.Validity.Contains(101),"primitive closed support still excludes unsupported value");
            Check(Text(copy)==Text(source),"primitive bounded support canonical roundtrip");
        }
        private static void OpenLowerSupport()
        {
            var source=Supported(null,100);
            var copy=Reopen(source);
            Check(!copy.Value.Validity.Min.HasValue,"primitive persistence retains open lower");
            Check(copy.Value.Validity.Max==100,"primitive persistence retains upper");
            Check(copy.Value.Validity.Quantity=="coefficient","open lower retains quantity");
            Check(copy.Value.Validity.Unit=="ohm","open lower retains unit");
            Check(Text(copy)==Text(source),"open lower primitive record deterministic");
        }
        private static void OpenUpperSupport()
        {
            var source=Supported(0,null);
            var copy=Reopen(source);
            Check(copy.Value.Validity.Min==0,"primitive persistence retains lower");
            Check(!copy.Value.Validity.Max.HasValue,"primitive persistence retains open upper");
            Check(copy.Value.Validity.Contains(double.MaxValue),"primitive explicit open support not replaced by finite sentinel");
            Check(!copy.Value.Validity.Contains(-1),"primitive open upper still enforces lower");
        }
        private static void ExplicitUnbounded()
        {
            var source=Supported(null,null);
            var copy=Reopen(source);
            Check(copy.Value.Validity!=null,"primitive explicit unbounded support survives JSON");
            Check(!copy.Value.Validity.Min.HasValue,"primitive explicit unbounded lower survives");
            Check(!copy.Value.Validity.Max.HasValue,"primitive explicit unbounded upper survives");
            Check(copy.Value.Validity.Quantity==source.Value.Validity.Quantity,"primitive unbounded support retains identity");
            Check(Text(copy)!=Text(Primitive()),"explicit unbounded support remains distinguishable from absent support on wire");
        }
        private static void ForeignSupport()
        {
            var source=Supported(-20,85,"ambient","C");
            Check(source.Value.Validity.Quantity=="ambient","primitive constructor cannot relabel input support quantity");
            Check(source.Value.Validity.Unit=="C","primitive constructor cannot relabel input support dimension");
            var copy=Reopen(source);
            Check(copy.Value.Name=="coefficient","foreign support cannot rename primary parameter");
            Check(copy.Value.Unit=="ohm","foreign support cannot change primary dimension");
            Range(copy.Value.Validity,source.Value.Validity,"primitive foreign support persistence");
        }
        private static void SingletonSupport()
        {
            var source=Supported(10,10);
            var copy=Reopen(source);
            Check(copy.Value.Validity.Min==10,"primitive singleton lower retained");
            Check(copy.Value.Validity.Max==10,"primitive singleton upper retained");
            Check(copy.Value.Validity.Contains(10),"primitive singleton remains supported at nominal");
            Check(!copy.Value.Validity.Contains(20),"primitive singleton cannot widen silently");
        }
        private static void ConstructorIsolation()
        {
            var parameter=P().ValidWithin(null,100);
            var component=Primitive(parameter:parameter);
            parameter.Validity=null;
            Check(component.Value.Validity!=null,"primitive constructor owns support snapshot");
            Check(component.Value.Validity.Max==100,"caller clearing cannot erase primitive upper support");
            component.Value.ValidWithin(1,50);
            Check(parameter.Validity==null,"primitive support edit cannot modify caller parameter");
        }
        private static void ReopenedIsolation()
        {
            var source=Supported(0,100);
            var copy=Reopen(source);
            copy.Value.Validity=null;
            Check(source.Value.Validity!=null,"reopened primitive support independently mutable");
            Check(source.Value.Validity.Max==100,"reopened mutation cannot erase original upper");
            Check(!ReferenceEquals(copy.Value,source.Value),"reopened primitive has distinct parameter object");
            Check(copy.Value.Typ==source.Value.Typ,"copy isolation cannot change scalar nominal");
        }
        private static void BodyRetained()
        {
            var source=Supported(null,100);
            var copy=Reopen(source);
            Check(copy.Length==source.Length,"support extension retains body length");
            Check(copy.Width==source.Width,"support extension retains body width");
            Check(copy.Height==source.Height,"support extension retains body height");
            Check(copy.BodyMaterial=="explicit body","support extension retains body material");
            Check(copy.LeadMaterial=="explicit lead","support extension retains lead material");
            Check(copy.BodyEvidence.Reference==Source.Reference,"support extension retains independent body evidence");
        }
        private static void TerminalsRetained()
        {
            var source=Supported(0,null);
            var copy=Reopen(source);
            Check(copy.Terminals.Count==2,"support extension retains exact terminal count");
            Check(copy.Terminals["P"]=="positive","support extension retains positive-node mapping");
            Check(copy.Terminals["N"]=="negative","support extension retains negative-node mapping");
            Check(copy.PinIds.SequenceEqual(source.PinIds),"support extension retains physical pin inventory order");
            Check(copy.Id==source.Id,"support extension retains component identity");
        }
        private static void DrivesRetained()
        {
            var source=Supported(null,null);
            var copy=Reopen(source);
            Check(copy.Drive.Before==1&&copy.Drive.During==1,"support extension cannot alter source setup");
            Check(copy.Environment.Before==25&&copy.Environment.During==25,"support extension cannot alter ambient setup");
            Check(copy.Pose.X==.01,"support extension retains pose X");
            Check(copy.Pose.Y==.02,"support extension retains pose Y");
            Check(copy.Pose.Z==.03,"support extension retains pose Z");
            Check(copy.Pose.Degrees==15,"support extension retains pose rotation");
        }
        private static void LegacyClosed()
        {
            var record=Record(Supported(0,100));
            Check(Value(record).Remove("validitySupport"),"fixture removes explicit extension");
            var copy=PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString());
            Check(copy.Value.Validity.Min==0,"legacy primitive lower supported");
            Check(copy.Value.Validity.Max==100,"legacy primitive upper supported");
            Check(copy.Value.Validity.Quantity==copy.Value.Name,"legacy quantity remains name-derived");
            Check(copy.Value.Validity.Unit==copy.Value.Unit,"legacy dimension remains coefficient-derived");
        }
        private static void LegacyAbsent()
        {
            var record=Record(Primitive());
            Value(record).Remove("validitySupport");
            var copy=PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString());
            Check(copy.Value.Validity==null,"old null pair still means no support claim");
            Check(copy.Value.Typ==10,"legacy null pair cannot change nominal");
            Check(copy.SeriesOhms==.1,"legacy null pair cannot change explicit series loss");
        }
        private static void LegacyHalfPair()
        {
            var record=Record(Supported(null,100));
            Value(record).Remove("validitySupport");
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString()),"legacy half-pair still refused without explicit support marker");
            Check(Value(record)["validityMaximum"].GetValue<double>()==100,"reader refusal cannot modify caller JSON node");
        }
        private static void ConflictingLower()
        {
            var record=Record(Supported(0,100));
            Value(record)["validityMinimum"]=1.0;
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString()),"primitive explicit/legacy lower conflict refused");
            Check(Value(record)["validityMinimum"].GetValue<double>()==1,"conflict reader never silently repairs input JSON");
        }
        private static void ConflictingUpper()
        {
            var record=Record(Supported(0,100));
            Value(record)["validitySupport"]["maximum"]=99;
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString()),"primitive explicit/legacy upper conflict refused");
            Check(Value(record)["validityMaximum"].GetValue<double>()==100,"conflict reader cannot rewrite legacy field");
        }
        private static void MissingExtensionMember()
        {
            var record=Record(Supported(0,100));
            Value(record)["validitySupport"].AsObject().Remove("unit");
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString()),"primitive support extension requires dimension");
            Check(!Value(record)["validitySupport"].AsObject().ContainsKey("unit"),"reader cannot invent missing support dimension");
        }
        private static void UnknownExtensionMember()
        {
            var record=Record(Supported(0,100));
            Value(record)["validitySupport"]["extra"]=1;
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString()),"primitive strict reader rejects unknown support properties");
            Check(Value(record)["validitySupport"]["extra"].GetValue<int>()==1,"unknown-property refusal leaves caller JSON untouched");
        }
        private static void RestrictedEditor()
        {
            var source=Supported(null,100);
            var field=Field(source);
            Check(field.HasRestrictedValidity,"open support remains visibly restricted in simple editor");
            Reject(()=>RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"assumption"),"simple editor still refuses changed restricted nominal");
            Check(source.Value.Typ==10,"restricted edit refusal leaves primitive nominal intact");
            Check(!source.Value.Validity.Min.HasValue,"restricted edit refusal leaves open lower intact");
        }
        private static void NoOpEditor()
        {
            var source=Supported(-20,85,"ambient","C");
            var copy=RetainedParameterEditor.Apply(source,Array.Empty<RetainedParameterChange>(),"");
            Range(copy.Value.Validity,source.Value.Validity,"empty retained edit preserves full support dimensions");
            Check(Text(copy)==Text(source),"empty retained edit preserves whole construction text");
            Check(copy.Value.Provenance.Reference==Source.Reference,"empty retained edit preserves scalar evidence");
        }
        private static void NoOpDraft()
        {
            var source=Supported(null,null);
            var draft=new RetainedParameterDraft(source);
            Check(!draft.IsDirty,"explicit unbounded support draft starts clean");
            Check(draft.Changes().Count==0,"explicit unbounded support draft has no implicit changes");
            var copy=draft.Commit();
            Check(copy.Value.Validity!=null,"clean draft commit cannot drop explicit unbounded support");
            Check(Text(copy)==Text(source),"clean draft commit retains whole supported construction");
        }
        private static void SimpleEdit()
        {
            var source=Primitive();
            var next=RetainedParameterEditor.Apply(source,new[] {Change(source,20)},"explicit scalar assumption");
            Check(next.Value.Typ==20,"unrestricted primitive editing still updates nominal");
            Check(next.Value.Validity==null,"unrestricted edit cannot invent restriction");
            Check(next.Value.Provenance.Reference=="explicit scalar assumption","unrestricted edit attributed");
            Check(source.Value.Typ==10,"unrestricted edit remains functional");
        }
        private static void OtherPrimitiveUnits()
        {
            foreach(var kind in Enum.GetValues<AssemblyPrimitive>())
            {
                var source=Primitive(kind);
                source.Value.ValidWithin(null,null);
                var copy=Reopen(source);
                Check(copy.Primitive==kind,"support extension retains primitive kind");
                Check(copy.Value.Unit==source.Value.Unit,"support extension preserves each primitive dimension");
                Check(copy.Value.Typ==source.Value.Typ,"support extension preserves each nominal");
                Check(copy.Value.Validity!=null,"all primitive kinds retain explicit unbounded value support");
                Check(copy.Value.FrequencyValidity==null,"all scalar primitives remain frequency-independent");
            }
        }
    }
}
