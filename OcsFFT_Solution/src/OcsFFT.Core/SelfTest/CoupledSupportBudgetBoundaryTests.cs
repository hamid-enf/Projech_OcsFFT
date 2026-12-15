using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledSupportBudgetBoundaryTests
    {
        public static void Run()
        {
            MaximumQuantity();
            MaximumUnit();
            EmptyLabels();
            DistinctEmptyAnnotation();
            WriterQuantity();
            WriterUnit();
            FixtureWriterQuantity();
            FixtureWriterUnit();
            ReaderQuantity();
            ReaderUnit();
            MissingQuantity();
            MissingUnit();
            MissingUpper();
            UnknownSupport();
            WrongMinimumType();
            WrongMaximumType();
            NullSupportCompatibility();
            NumericLabel();
            ArraySupport();
            BooleanSupport();
            DuplicateSupport();
            CanonicalBudget();
        }
        private static CoupledFamilyExperiment WithLabels(string quantity,string unit,bool fixture=false)
        {
            var p=Experiment();
            var values=(fixture?p.FixtureInputs:p.ModelInputs).ToArray();
            values[0].Validity=new ValidityRange(quantity,unit,null,null);
            return fixture?Rebuild(p,fixture:values):Rebuild(p,model:values);
        }
        private static JsonObject Root() => CoupledRecord(WithLabels("q","u"));
        private static JsonObject Metadata(JsonObject root) => ModelRow(root)["validitySupport"].AsObject();
        private static void Refuse(JsonObject root,string reason) => Reject(()=>CoupledFamilyJson.Read(root.ToJsonString()),reason);
        private static void MaximumQuantity()
        {
            string label=new string('q',100);
            var p=WithLabels(label,"u");
            var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(p));
            Check(next.ModelInputs.First().Validity.Quantity==label,"maximum support quantity accepted without truncation");
            Check(next.ModelInputs.First().Validity.Unit=="u","maximum quantity cannot exchange unit");
        }
        private static void MaximumUnit()
        {
            string label=new string('u',40);
            var p=WithLabels("q",label);
            var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(p));
            Check(next.ModelInputs.First().Validity.Unit==label,"maximum support unit accepted without truncation");
            Check(next.ModelInputs.First().Validity.Quantity=="q","maximum unit cannot exchange quantity");
        }
        private static void EmptyLabels()
        {
            var p=WithLabels("","");
            var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(p)).ModelInputs.First();
            Check(next.Validity.Quantity=="","existing empty support quantity retained exactly");
            Check(next.Validity.Unit=="","existing empty support unit retained exactly");
            Check(next.Validity.Min==null&&next.Validity.Max==null,"empty labels do not imply numerical bounds");
        }
        private static void DistinctEmptyAnnotation()
        {
            string absent=CoupledFamilyJson.Write(Experiment());
            string explicitEmpty=CoupledFamilyJson.Write(WithLabels("",""));
            Check(absent!=explicitEmpty,"empty explicit annotation distinct from no annotation");
            Check(explicitEmpty.Contains("validitySupport"),"empty labels do not suppress support object");
        }
        private static void WriterQuantity()
        {
            var p=WithLabels(new string('q',101),"u");
            Reject(()=>CoupledFamilyJson.Write(p),"model writer refuses oversized quantity");
            Check(p.ModelInputs.First().Validity.Quantity.Length==101,"writer refusal cannot truncate retained source metadata");
        }
        private static void WriterUnit()
        {
            var p=WithLabels("q",new string('u',41));
            Reject(()=>CoupledFamilyJson.Write(p),"model writer refuses oversized unit");
            Check(p.ModelInputs.First().Validity.Unit.Length==41,"writer refusal cannot rewrite source unit");
        }
        private static void FixtureWriterQuantity()
        {
            var p=WithLabels(new string('q',101),"u",true);
            Reject(()=>CoupledFamilyJson.Write(p),"fixture writer obeys same quantity budget as model");
            Check(p.FixtureInputs.First().Validity.Quantity.Length==101,"fixture writer cannot silently trim quantity");
        }
        private static void FixtureWriterUnit()
        {
            var p=WithLabels("q",new string('u',41),true);
            Reject(()=>CoupledFamilyJson.Write(p),"fixture writer obeys same unit budget as model");
            Check(p.FixtureInputs.First().Validity.Unit.Length==41,"fixture writer cannot silently trim unit");
        }
        private static void ReaderQuantity()
        {
            var root=Root();
            Metadata(root)["quantity"]=new string('q',101);
            Refuse(root,"reader refuses oversized quantity before domain adoption");
        }
        private static void ReaderUnit()
        {
            var root=Root();
            Metadata(root)["unit"]=new string('u',41);
            Refuse(root,"reader refuses oversized unit before domain adoption");
        }
        private static void MissingQuantity()
        {
            var root=Root();
            Check(Metadata(root).Remove("quantity"),"fixture removes required quantity member");
            Refuse(root,"missing quantity is not explicit empty string");
        }
        private static void MissingUnit()
        {
            var root=Root();
            Check(Metadata(root).Remove("unit"),"fixture removes required unit member");
            Refuse(root,"missing unit is not explicit empty string");
        }
        private static void MissingUpper()
        {
            var root=Root();
            Check(Metadata(root).Remove("maximum"),"fixture removes required upper-bound member");
            Refuse(root,"missing upper member is not explicitly open support");
        }
        private static void UnknownSupport()
        {
            var root=Root();
            Metadata(root)["frequency"]=1000;
            Refuse(root,"value-support object cannot introduce hidden frequency law");
        }
        private static void WrongMinimumType()
        {
            var root=Root();
            Metadata(root)["minimum"]="0";
            Refuse(root,"quoted support bound cannot be coerced");
        }
        private static void WrongMaximumType()
        {
            var root=Root();
            Metadata(root)["maximum"]=true;
            Refuse(root,"boolean support bound refused");
        }
        private static void NullSupportCompatibility()
        {
            var root=CoupledRecord();
            ModelRow(root)["validitySupport"]=null;
            var next=CoupledFamilyJson.Read(root.ToJsonString());
            Check(next.ModelInputs.First().Validity==null,"explicit null optional extension retains absent legacy semantics");
            Check(!CoupledFamilyJson.Write(next).Contains("validitySupport"),"null optional extension normalizes to absent without invented metadata");
        }
        private static void NumericLabel()
        {
            var root=Root();
            Metadata(root)["quantity"]=5;
            Refuse(root,"numeric support quantity cannot become string label");
        }
        private static void ArraySupport()
        {
            var root=Root();
            ModelRow(root)["validitySupport"]=new JsonArray();
            Refuse(root,"array cannot replace explicit support object");
        }
        private static void BooleanSupport()
        {
            var root=Root();
            ModelRow(root)["validitySupport"]=false;
            Refuse(root,"boolean cannot replace explicit support object");
        }
        private static void DuplicateSupport()
        {
            string wire=CoupledFamilyJson.Write(WithLabels("q","u"));
            wire=wire.Replace("\"quantity\":","\"quantity\": \"other\", \"quantity\":");
            Reject(()=>CoupledFamilyJson.Read(wire),"duplicate support quantity cannot silently choose last authority");
        }
        private static void CanonicalBudget()
        {
            var p=WithLabels(new string('q',100),new string('u',40));
            string wire=CoupledFamilyJson.Write(p);
            string again=CoupledFamilyJson.Write(CoupledFamilyJson.Read(wire));
            Check(wire==again,"maximum support labels retain canonical coupled roundtrip");
            Check(p.ModelInputs.First().Validity.Quantity.Length==100,"canonical serialization cannot mutate source quantity");
            Check(p.ModelInputs.First().Validity.Unit.Length==40,"canonical serialization cannot mutate source unit");
        }
    }
}
