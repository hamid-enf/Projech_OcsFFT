using System;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledStrictInputRecordTests
    {
        public static void Run()
        {
            MissingModel();
            NullModel();
            MissingFixture();
            NullFixture();
            MissingModelRow();
            DuplicateModel();
            NullModelRow();
            ExtraModel();
            MissingFixtureRow();
            DuplicateFixture();
            NullFixtureRow();
            ExtraFixture();
            ModelWrongUnit();
            FixtureWrongUnit();
            ModelQuotedValue();
            FixtureBooleanValue();
            ModelNullSource();
            FixtureBlankReference();
            ModelNegativeUncertainty();
            FixtureOversizedPage();
            SourceNumericKind();
            UnknownRow();
            VersionMismatch();
            UnknownLaw();
            UnknownRoot();
            DuplicateRoot();
            DuplicateScalar();
            Malformed();
            Recovery();
        }
        private static void Refuse(JsonObject root,string reason)
        {
            string wire=root.ToJsonString();
            Reject(()=>CoupledFamilyJson.Read(wire),reason);
            Check(root.ToJsonString()==wire,"strict coupled input refusal cannot edit caller record");
        }
        private static void MissingModel()
        {
            var root=CoupledRecord();
            Check(root.Remove("model"),"fixture removes required model array");
            Refuse(root,"missing model cannot infer educational coefficients");
        }
        private static void NullModel()
        {
            var root=CoupledRecord();
            root["model"]=null;
            Refuse(root,"null model cannot become preset");
        }
        private static void MissingFixture()
        {
            var root=CoupledRecord();
            Check(root.Remove("fixture"),"fixture removes required source setup");
            Refuse(root,"missing fixture cannot infer source network");
        }
        private static void NullFixture()
        {
            var root=CoupledRecord();
            root["fixture"]=null;
            Refuse(root,"null fixture cannot become default setup");
        }
        private static void MissingModelRow()
        {
            var root=CoupledRecord();
            root["model"].AsArray().RemoveAt(0);
            Refuse(root,"missing relay turns cannot be inferred from physical package");
        }
        private static void DuplicateModel()
        {
            var root=CoupledRecord();
            root["model"].AsArray()[1]=ModelRow(root).DeepClone();
            Refuse(root,"duplicate model key cannot hide missing independent coefficient");
        }
        private static void NullModelRow()
        {
            var root=CoupledRecord();
            root["model"].AsArray()[0]=null;
            Refuse(root,"null model coefficient refused");
        }
        private static void ExtraModel()
        {
            var root=CoupledRecord();
            root["model"].AsArray().Add(ModelRow(root).DeepClone());
            Refuse(root,"extra model coefficient cannot be dropped");
        }
        private static void MissingFixtureRow()
        {
            var root=CoupledRecord();
            root["fixture"].AsArray().RemoveAt(0);
            Refuse(root,"missing source coefficient cannot infer voltage");
        }
        private static void DuplicateFixture()
        {
            var root=CoupledRecord();
            root["fixture"].AsArray()[1]=FixtureRow(root).DeepClone();
            Refuse(root,"duplicate fixture key cannot hide independent source/load");
        }
        private static void NullFixtureRow()
        {
            var root=CoupledRecord();
            root["fixture"].AsArray()[0]=null;
            Refuse(root,"null fixture coefficient refused");
        }
        private static void ExtraFixture()
        {
            var root=CoupledRecord();
            root["fixture"].AsArray().Add(FixtureRow(root).DeepClone());
            Refuse(root,"extra fixture coefficient cannot be dropped");
        }
        private static void ModelWrongUnit()
        {
            var root=CoupledRecord();
            ModelRow(root)["unit"]="V";
            Refuse(root,"relay turns cannot be imported as voltage");
        }
        private static void FixtureWrongUnit()
        {
            var root=CoupledRecord();
            FixtureRow(root)["unit"]="invented";
            Refuse(root,"fixture dimensional contract remains exact");
        }
        private static void ModelQuotedValue()
        {
            var root=CoupledRecord();
            ModelRow(root)["value"]="700";
            Refuse(root,"quoted model scalar cannot be coerced");
        }
        private static void FixtureBooleanValue()
        {
            var root=CoupledRecord();
            FixtureRow(root)["value"]=true;
            Refuse(root,"boolean fixture scalar refused");
        }
        private static void ModelNullSource()
        {
            var root=CoupledRecord();
            ModelRow(root)["source"]=null;
            Refuse(root,"model attribution cannot be omitted");
        }
        private static void FixtureBlankReference()
        {
            var root=CoupledRecord();
            FixtureRow(root)["source"].AsObject()["reference"]=" ";
            Refuse(root,"blank source setup attribution refused");
        }
        private static void ModelNegativeUncertainty()
        {
            var root=CoupledRecord();
            ModelRow(root)["source"].AsObject()["uncertaintyPct"]=-1;
            Refuse(root,"negative model evidence uncertainty refused");
        }
        private static void FixtureOversizedPage()
        {
            var root=CoupledRecord();
            FixtureRow(root)["source"].AsObject()["page"]=new string('p',501);
            Refuse(root,"overbudget fixture evidence page refused");
        }
        private static void SourceNumericKind()
        {
            var root=CoupledRecord();
            ModelRow(root)["source"].AsObject()["kind"]="5";
            Refuse(root,"source kind must be named enum not numeric string");
        }
        private static void UnknownRow()
        {
            var root=CoupledRecord();
            ModelRow(root)["adaptivePhysics"]=true;
            Refuse(root,"unknown scalar property cannot add hidden model law");
        }
        private static void VersionMismatch()
        {
            var root=CoupledRecord();
            root["version"]=3;
            Refuse(root,"pressure-contact schema cannot omit retained pressure contact construction");
            root["version"]=999;
            Refuse(root,"unknown coupled schema refused");
        }
        private static void UnknownLaw()
        {
            var root=CoupledRecord();
            root["law"]="invented";
            Refuse(root,"unknown coupled law refused");
        }
        private static void UnknownRoot()
        {
            var root=CoupledRecord();
            root["competingGraph"]=new JsonObject();
            Refuse(root,"coupled fixture cannot smuggle competing graph authority");
        }
        private static void DuplicateRoot()
        {
            string wire=CoupledFamilyJson.Write(Experiment());
            wire=wire.Replace("\"version\":","\"version\": 999, \"version\":");
            Reject(()=>CoupledFamilyJson.Read(wire),"duplicate version cannot hide unsupported earlier authority");
        }
        private static void DuplicateScalar()
        {
            string wire=CoupledFamilyJson.Write(Experiment());
            wire=wire.Replace("\"value\":","\"value\": 0, \"value\":");
            Reject(()=>CoupledFamilyJson.Read(wire),"duplicate scalar value cannot last-write-win");
        }
        private static void Malformed()
        {
            Reject(()=>CoupledFamilyJson.Read(null),"null coupled record refused");
            Reject(()=>CoupledFamilyJson.Read(""),"empty coupled record refused");
            Reject(()=>CoupledFamilyJson.Read("{"),"truncated coupled record refused");
            Reject(()=>CoupledFamilyJson.Read("[]"),"array coupled root refused");
            Reject(()=>CoupledFamilyJson.Read(new string(' ',262145)),"oversized coupled record refused");
        }
        private static void Recovery()
        {
            var root=CoupledRecord();
            ModelRow(root)["value"]=0;
            Refuse(root,"invalid intermediate turn count refused");
            var next=CoupledFamilyJson.Read(CoupledFamilyJson.Write(Experiment()));
            Check(next.Relay.Value("turns")==700,"valid import available after malformed model refusal");
            Check(next.Package.Pins.Count==5,"recovery retains physical relay inventory");
            Check(next.FixtureInputs!=null,"recovery retains explicit source setup");
        }
    }
}
