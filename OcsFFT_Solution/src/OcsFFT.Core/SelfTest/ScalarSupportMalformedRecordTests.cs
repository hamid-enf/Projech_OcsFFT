using System;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ScalarSupportMalformedRecordTests
    {
        public static void Run()
        {
            MissingQuantity();
            MissingUnit();
            MissingMinimum();
            MissingMaximum();
            NullQuantity();
            NullUnit();
            QuantityBudget();
            UnitBudget();
            UnknownProperty();
            DuplicateQuantity();
            DuplicateMinimum();
            WrongQuantityType();
            WrongUnitType();
            WrongMinimumType();
            WrongMaximumType();
            WrongSupportShape();
            ReversedInterval();
            NominalOutside();
            LowerRepresentationConflict();
            UpperRepresentationConflict();
            NullRepresentationConflict();
            LegacyHalfPair();
            ExplicitOpenAccepted();
            ExplicitUnboundedAccepted();
        }
        private static JsonObject Record()
        {
            return Object(Text(Primitive(parameter:P().ValidWithin(0,100))));
        }
        private static JsonObject Value(JsonObject record) => record["value"].AsObject();
        private static JsonObject Support(JsonObject record) => Value(record)["validitySupport"].AsObject();
        private static void Refuse(JsonObject record,string name)
        {
            string text=record.ToJsonString();
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(text),name);
            Check(record.ToJsonString()==text,"refused scalar record is not rewritten by reader");
        }
        private static void MissingQuantity()
        {
            var record=Record();
            Check(Support(record).Remove("quantity"),"fixture removes quantity");
            Refuse(record,"explicit support quantity required");
        }
        private static void MissingUnit()
        {
            var record=Record();
            Check(Support(record).Remove("unit"),"fixture removes unit");
            Refuse(record,"explicit support unit required");
        }
        private static void MissingMinimum()
        {
            var record=Record();
            Check(Support(record).Remove("minimum"),"fixture removes minimum");
            Refuse(record,"explicit support lower member required even when open support is allowed");
        }
        private static void MissingMaximum()
        {
            var record=Record();
            Check(Support(record).Remove("maximum"),"fixture removes maximum");
            Refuse(record,"explicit support upper member required even when open support is allowed");
        }
        private static void NullQuantity()
        {
            var record=Record();
            Support(record)["quantity"]=null;
            Refuse(record,"null support quantity cannot be inferred from coefficient name");
            Check(Value(record)["name"].GetValue<string>()=="coefficient","null support quantity refusal leaves coefficient name");
        }
        private static void NullUnit()
        {
            var record=Record();
            Support(record)["unit"]=null;
            Refuse(record,"null support unit cannot be inferred from coefficient dimension");
            Check(Value(record)["unit"].GetValue<string>()=="ohm","null support unit refusal leaves coefficient dimension");
        }
        private static void QuantityBudget()
        {
            var record=Record();
            Support(record)["quantity"]=new string('q',101);
            Refuse(record,"oversized support quantity refused");
            Support(record)["quantity"]=new string('q',100);
            var copy=PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString());
            Check(copy.Value.Validity.Quantity.Length==100,"supported quantity label maximum accepted");
        }
        private static void UnitBudget()
        {
            var record=Record();
            Support(record)["unit"]=new string('u',41);
            Refuse(record,"oversized support dimension refused");
            Support(record)["unit"]=new string('u',40);
            var copy=PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString());
            Check(copy.Value.Validity.Unit.Length==40,"supported support unit maximum accepted");
        }
        private static void UnknownProperty()
        {
            var record=Record();
            Support(record)["inventedLaw"]=true;
            Refuse(record,"unknown support extension field refused by strict assembly reader");
        }
        private static void DuplicateQuantity()
        {
            string text=Text(Primitive(parameter:P().ValidWithin(0,100)));
            const string token="\"quantity\": \"coefficient\"";
            Check(text.Contains(token),"duplicate quantity fixture identifies extension field");
            string malformed=text.Replace(token,token+", \"quantity\": \"other\"");
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(malformed),"duplicate extension quantity refused before deserialization");
        }
        private static void DuplicateMinimum()
        {
            string text=Text(Primitive(parameter:P().ValidWithin(0,100)));
            const string token="\"minimum\": 0";
            Check(text.Contains(token),"duplicate minimum fixture identifies extension field");
            string malformed=text.Replace(token,token+", \"minimum\": 1");
            Reject(()=>PhysicalAssemblyJson.ReadComponentConstruction(malformed),"duplicate extension lower bound refused before deserialization");
        }
        private static void WrongQuantityType()
        {
            var record=Record();
            Support(record)["quantity"]=123;
            Refuse(record,"numeric support quantity cannot be coerced to a label");
        }
        private static void WrongUnitType()
        {
            var record=Record();
            Support(record)["unit"]=true;
            Refuse(record,"boolean support dimension cannot be coerced to a string");
        }
        private static void WrongMinimumType()
        {
            var record=Record();
            Support(record)["minimum"]="0";
            Refuse(record,"quoted lower support bound refused");
            Support(record)["minimum"]=new JsonArray(0);
            Refuse(record,"array lower support bound refused");
        }
        private static void WrongMaximumType()
        {
            var record=Record();
            Support(record)["maximum"]="100";
            Refuse(record,"quoted upper support bound refused");
            Support(record)["maximum"]=false;
            Refuse(record,"boolean upper support bound refused");
        }
        private static void WrongSupportShape()
        {
            var record=Record();
            Value(record)["validitySupport"]=new JsonArray();
            Refuse(record,"support extension cannot be an array");
            Value(record)["validitySupport"]="support";
            Refuse(record,"support extension cannot be a string");
        }
        private static void ReversedInterval()
        {
            var record=Record();
            Value(record)["validityMinimum"]=100;
            Value(record)["validityMaximum"]=0;
            Support(record)["minimum"]=100;
            Support(record)["maximum"]=0;
            Refuse(record,"matching explicit and legacy reversed pair still refused");
        }
        private static void NominalOutside()
        {
            var record=Record();
            Value(record)["validityMinimum"]=11;
            Support(record)["minimum"]=11;
            Refuse(record,"matching support pair excluding primitive nominal refused by domain constructor");
            Check(Value(record)["value"].GetValue<double>()==10,"failed support import cannot clamp nominal");
        }
        private static void LowerRepresentationConflict()
        {
            var record=Record();
            Support(record)["minimum"]=1;
            Refuse(record,"extension lower may not disagree with legacy lower");
            Check(Value(record)["validityMinimum"].GetValue<double>()==0,"lower conflict cannot normalize legacy field silently");
        }
        private static void UpperRepresentationConflict()
        {
            var record=Record();
            Support(record)["maximum"]=99;
            Refuse(record,"extension upper may not disagree with legacy upper");
            Check(Value(record)["validityMaximum"].GetValue<double>()==100,"upper conflict cannot normalize legacy field silently");
        }
        private static void NullRepresentationConflict()
        {
            var record=Record();
            Support(record)["minimum"]=null;
            Refuse(record,"explicit open lower cannot disagree with finite legacy lower");
            Support(record)["minimum"]=0;
            Support(record)["maximum"]=null;
            Refuse(record,"explicit open upper cannot disagree with finite legacy upper");
        }
        private static void LegacyHalfPair()
        {
            var record=Record();
            Check(Value(record).Remove("validitySupport"),"fixture removes lossless support extension");
            Value(record)["validityMinimum"]=null;
            Refuse(record,"legacy incomplete pair remains ambiguous and refused");
        }
        private static void ExplicitOpenAccepted()
        {
            var record=Record();
            Value(record)["validityMinimum"]=null;
            Support(record)["minimum"]=null;
            var copy=PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString());
            Check(!copy.Value.Validity.Min.HasValue,"matching explicit open lower accepted");
            Check(copy.Value.Validity.Max==100,"matching explicit open lower retains upper");
            Check(copy.Value.Validity.Quantity=="coefficient","matching open support retains label");
        }
        private static void ExplicitUnboundedAccepted()
        {
            var record=Record();
            Value(record)["validityMinimum"]=null;
            Value(record)["validityMaximum"]=null;
            Support(record)["minimum"]=null;
            Support(record)["maximum"]=null;
            var copy=PhysicalAssemblyJson.ReadComponentConstruction(record.ToJsonString());
            Check(copy.Value.Validity!=null,"explicit matching unbounded marker accepted");
            Check(!copy.Value.Validity.Min.HasValue,"matching unbounded lower retained");
            Check(!copy.Value.Validity.Max.HasValue,"matching unbounded upper retained");
            Check(copy.Value.Typ==10,"unbounded marker cannot change nominal");
        }
    }
}
