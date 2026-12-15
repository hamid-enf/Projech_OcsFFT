using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPortableSupportBoundaryTests
    {
        public static void Run()
        {
            LegacyAbsent();
            Closed();
            Lower();
            Upper();
            Unbounded();
            Singleton();
            Multiple();
            MaximumQuantity();
            MaximumUnit();
            EmptyLabels();
            WriterQuantity();
            WriterUnit();
            RequiredQuantity();
            RequiredUnit();
            RequiredMinimum();
            RequiredMaximum();
            NullQuantity();
            NullUnit();
            OversizedQuantity();
            OversizedUnit();
            Reversed();
            Excluded();
            WrongMinimum();
            WrongMaximum();
            UnknownProperty();
            NullSupport();
            WrongSupportShape();
            DuplicateProperty();
            Canonical();
            MetadataIsolation();
        }
        private static SwitchExperimentDocument Roundtrip(SwitchExperimentDocument p) => SwitchExperimentDocument.FromJson(p.ToJson());
        private static JsonObject Meta(JsonObject root) => Setting(root)["validitySupport"].AsObject();
        private static JsonObject Root() => Record(Supported(.01,.1));
        private static void LegacyAbsent()
        {
            var p=Document();
            Check(!p.ToJson().Contains("validitySupport"),"absent support leaves legacy switch record unchanged");
            var next=Roundtrip(p);
            Check(next.Assembly.Electrical.Parameters.All(v=>v.Validity==null),"legacy support absence retained");
            Check(p.ToJson()==next.ToJson(),"legacy record canonical roundtrip");
        }
        private static void Closed()
        {
            var p=Roundtrip(Supported(.01,.1));
            CheckSupport(p.Assembly.Electrical["closedResistance"],.01,.1);
            Check(p.Assembly.Electrical["closedResistance"].Typ==.05,"support cannot change contact value");
        }
        private static void Lower()
        {
            var p=Roundtrip(Supported(.01,null));
            CheckSupport(p.Assembly.Electrical["closedResistance"],.01,null);
            Check(p.Assembly.Electrical["closedResistance"].IsExact,"open validity bound is not coefficient uncertainty");
        }
        private static void Upper()
        {
            var p=Roundtrip(Supported(null,.1));
            CheckSupport(p.Assembly.Electrical["closedResistance"],null,.1);
            Check(p.Assembly.Physical.Pins.Count==3,"support cannot truncate physical pinout");
        }
        private static void Unbounded()
        {
            var p=Roundtrip(Supported());
            CheckSupport(p.Assembly.Electrical["closedResistance"],null,null);
            Check(p.Assembly.Electrical["closedResistance"].Validity!=null,"explicit unbounded support not omitted");
        }
        private static void Singleton()
        {
            var p=Roundtrip(Supported(.05,.05));
            CheckSupport(p.Assembly.Electrical["closedResistance"],.05,.05);
            Check(p.Assembly.Electrical["closedResistance"].Validity.Contains(.05),"portable singleton includes nominal");
        }
        private static void Multiple()
        {
            var a=Assembly();
            var inputs=Inputs(a.Electrical);
            inputs["closedResistance"].Validity=new ValidityRange("retained axis","retained unit",.01,null);
            inputs["openResistance"].Validity=new ValidityRange("leakage axis","foreign unit",null,2e8);
            var m=Rebuild(a.Electrical,values:inputs);
            var next=Roundtrip(Document(new SwitchEducationalAssembly(m,a.Physical,a.Bounce))).Assembly.Electrical;
            CheckSupport(next["closedResistance"],.01,null);
            Check(next["openResistance"].Validity.Quantity=="leakage axis","second independent support quantity retained");
            Check(next["openResistance"].Validity.Unit=="foreign unit","second independent support unit retained");
            Check(next["openResistance"].Validity.Max==2e8,"second independent bound retained");
            Check(next["operateDelay"].Validity==null,"unrelated support not invented");
        }
        private static void MaximumQuantity()
        {
            string label=new string('q',100);
            var p=Roundtrip(Supported(quantity:label));
            Check(p.Assembly.Electrical["closedResistance"].Validity.Quantity==label,"maximum support quantity retained without truncation");
        }
        private static void MaximumUnit()
        {
            string label=new string('u',40);
            var p=Roundtrip(Supported(unit:label));
            Check(p.Assembly.Electrical["closedResistance"].Validity.Unit==label,"maximum support unit retained without truncation");
        }
        private static void EmptyLabels()
        {
            var p=Roundtrip(Supported(quantity:"",unit:""));
            var range=p.Assembly.Electrical["closedResistance"].Validity;
            Check(range.Quantity==""&&range.Unit=="","explicit empty support labels preserved");
            Check(range.Min==null&&range.Max==null,"empty labels cannot imply bounds");
        }
        private static void WriterQuantity()
        {
            var p=Supported(quantity:new string('q',101));
            Reject(()=>p.ToJson(),"writer refuses oversized support quantity rather than losing metadata");
            Check(p.Assembly.Electrical["closedResistance"].Validity.Quantity.Length==101,"writer cannot truncate source quantity");
        }
        private static void WriterUnit()
        {
            var p=Supported(unit:new string('u',41));
            Reject(()=>p.ToJson(),"writer refuses oversized support unit");
            Check(p.Assembly.Electrical["closedResistance"].Validity.Unit.Length==41,"writer cannot truncate source unit");
        }
        private static void RequiredQuantity()
        {
            var root=Root();
            Check(Meta(root).Remove("quantity"),"fixture removes required quantity");
            Refuse(root,"missing support quantity cannot become parameter name");
        }
        private static void RequiredUnit()
        {
            var root=Root();
            Check(Meta(root).Remove("unit"),"fixture removes required unit");
            Refuse(root,"missing support unit cannot become coefficient unit");
        }
        private static void RequiredMinimum()
        {
            var root=Root();
            Check(Meta(root).Remove("minimum"),"fixture removes required nullable minimum");
            Refuse(root,"missing minimum is not explicit open support");
        }
        private static void RequiredMaximum()
        {
            var root=Root();
            Check(Meta(root).Remove("maximum"),"fixture removes required nullable maximum");
            Refuse(root,"missing maximum is not explicit open support");
        }
        private static void NullQuantity()
        {
            var root=Root();
            Meta(root)["quantity"]=null;
            Refuse(root,"null support quantity refused");
        }
        private static void NullUnit()
        {
            var root=Root();
            Meta(root)["unit"]=null;
            Refuse(root,"null support unit refused");
        }
        private static void OversizedQuantity()
        {
            var root=Root();
            Meta(root)["quantity"]=new string('q',101);
            Refuse(root,"oversized imported quantity refused");
        }
        private static void OversizedUnit()
        {
            var root=Root();
            Meta(root)["unit"]=new string('u',41);
            Refuse(root,"oversized imported unit refused");
        }
        private static void Reversed()
        {
            var root=Root();
            Meta(root)["minimum"]=.1;
            Meta(root)["maximum"]=.01;
            Refuse(root,"reversed imported support refused");
        }
        private static void Excluded()
        {
            var root=Root();
            Meta(root)["minimum"]=.06;
            Refuse(root,"support excluding actual coefficient refused");
        }
        private static void WrongMinimum()
        {
            var root=Root();
            Meta(root)["minimum"]="0.01";
            Refuse(root,"quoted lower support cannot be coerced");
        }
        private static void WrongMaximum()
        {
            var root=Root();
            Meta(root)["maximum"]=true;
            Refuse(root,"boolean upper support refused");
        }
        private static void UnknownProperty()
        {
            var root=Root();
            Meta(root)["frequency"]=1000;
            Refuse(root,"support object cannot introduce hidden frequency law");
        }
        private static void NullSupport()
        {
            var root=Root();
            Setting(root)["validitySupport"]=null;
            Refuse(root,"present support extension must be explicit complete object");
        }
        private static void WrongSupportShape()
        {
            var root=Root();
            Setting(root)["validitySupport"]=new JsonArray();
            Refuse(root,"support array cannot replace object");
        }
        private static void DuplicateProperty()
        {
            string wire=Supported().ToJson().Replace("\"quantity\":","\"quantity\": \"other\", \"quantity\":");
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"duplicate support quantity cannot choose last authority");
        }
        private static void Canonical()
        {
            var p=Supported(.01,null);
            string first=p.ToJson();
            string second=Roundtrip(p).ToJson();
            Check(first==second,"new switch support canonical roundtrip");
            Check(first.Contains("validitySupport"),"support extension actually emitted");
            Check(first.Contains("retained axis"),"foreign support axis actually serialized");
        }
        private static void MetadataIsolation()
        {
            var p=Supported(.01,.1);
            var root=Record(p);
            Meta(root)["quantity"]="edited";
            var loaded=SwitchExperimentDocument.FromJson(root.ToJsonString());
            CheckSupport(p.Assembly.Electrical["closedResistance"],.01,.1);
            Check(loaded.Assembly.Electrical["closedResistance"].Validity.Quantity=="edited","explicit wire edit adopted only by new document");
        }
    }
}
