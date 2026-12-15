using System;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchMalformedDocumentBoundaryTests
    {
        public static void Run()
        {
            Null();
            Empty();
            Blank();
            Truncated();
            WrongRoot();
            Oversized();
            ExcessDepth();
            DuplicateVersion();
            DuplicateSetting();
            DuplicateCoordinate();
            DuplicateCommand();
            DuplicateProvenance();
            UnknownRoot();
            MissingVersion();
            UnknownVersion();
            WrongVersionType();
            WrongVersionFraction();
            WrongLaw();
            MissingLaw();
            NullLaw();
            WrongLawShape();
            ExtraDocument();
            Comments();
            TrailingComma();
            NumericOverflow();
            CoordinateType();
            PositionOverflow();
            ParseCause();
            ShapeCause();
            CallerUnchanged();
            Recovery();
        }
        private static void Null() => Reject(()=>SwitchExperimentDocument.FromJson(null),"null switch document refused");
        private static void Empty() => Reject(()=>SwitchExperimentDocument.FromJson(""),"empty switch document refused through argument contract");
        private static void Blank() => Reject(()=>SwitchExperimentDocument.FromJson(" \n\t"),"blank switch document refused");
        private static void Truncated() => Reject(()=>SwitchExperimentDocument.FromJson("{"),"truncated switch document refused through argument contract");
        private static void WrongRoot()
        {
            Reject(()=>SwitchExperimentDocument.FromJson("[]"),"array root cannot replace switch object");
            Reject(()=>SwitchExperimentDocument.FromJson("true"),"boolean root cannot replace switch object");
            Reject(()=>SwitchExperimentDocument.FromJson("null"),"null root cannot replace switch object");
        }
        private static void Oversized()
        {
            string text=new string(' ',1048577);
            Reject(()=>SwitchExperimentDocument.FromJson(text),"input beyond one-megacharacter budget refused before parse");
            Check(text.Length==1048577,"input budget refusal cannot alter caller text");
        }
        private static void ExcessDepth()
        {
            string text=new string('[',21)+"0"+new string(']',21);
            Reject(()=>SwitchExperimentDocument.FromJson(text),"deep malformed input refused without raw parse exception leak");
        }
        private static void DuplicateVersion()
        {
            string wire=Document().ToJson().Replace("\"schemaVersion\":","\"schemaVersion\": 99, \"schemaVersion\":");
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"duplicate schema version cannot choose last authority");
        }
        private static void DuplicateSetting()
        {
            string wire=Document().ToJson().Replace("\"value\":","\"value\": 0, \"value\":");
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"duplicate scalar value refused");
        }
        private static void DuplicateCoordinate()
        {
            string wire=Document().ToJson().Replace("\"x\":","\"x\": 0, \"x\":");
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"duplicate physical coordinate refused");
        }
        private static void DuplicateCommand()
        {
            string wire=Document().ToJson().Replace("\"seconds\":","\"seconds\": 0, \"seconds\":");
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"duplicate command clock refused");
        }
        private static void DuplicateProvenance()
        {
            string wire=Document().ToJson().Replace("\"reference\":","\"reference\": \"invented\", \"reference\":");
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"duplicate source authority refused");
        }
        private static void UnknownRoot()
        {
            var root=Record();
            root["hiddenSolver"]=true;
            Refuse(root,"unknown root cannot introduce competing simulator");
        }
        private static void MissingVersion()
        {
            var root=Record();
            Check(root.Remove("schemaVersion"),"fixture removes schema version");
            Refuse(root,"missing version cannot default to current schema");
        }
        private static void UnknownVersion()
        {
            var root=Record();
            root["schemaVersion"]=99;
            Refuse(root,"unknown schema refused");
        }
        private static void WrongVersionType()
        {
            var root=Record();
            root["schemaVersion"]="1";
            Refuse(root,"quoted version cannot be coerced");
        }
        private static void WrongVersionFraction()
        {
            var root=Record();
            root["schemaVersion"]=1.5;
            Refuse(root,"fractional version refused through argument boundary");
        }
        private static void WrongLaw()
        {
            var root=Record();
            root["law"]="ideal-switch";
            Refuse(root,"unknown constitutive law cannot become finite-contact substitute");
        }
        private static void MissingLaw()
        {
            var root=Record();
            Check(root.Remove("law"),"fixture removes explicit law");
            Refuse(root,"missing law cannot infer current model");
        }
        private static void NullLaw()
        {
            var root=Record();
            root["law"]=null;
            Refuse(root,"null law refused");
        }
        private static void WrongLawShape()
        {
            var root=Record();
            root["law"]=new JsonObject();
            Refuse(root,"object law field refused through argument boundary");
        }
        private static void ExtraDocument()
        {
            string wire=Document().ToJson()+" {}";
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"second trailing JSON authority refused");
        }
        private static void Comments()
        {
            string wire="/* unsupported comment */"+Document().ToJson();
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"nonstandard comment cannot enter strict document");
        }
        private static void TrailingComma()
        {
            string wire=Document().ToJson();
            wire=wire.Insert(wire.LastIndexOf('}'),",");
            Reject(()=>SwitchExperimentDocument.FromJson(wire),"trailing root comma refused");
        }
        private static void NumericOverflow()
        {
            var root=Record();
            Setting(root)["value"]=double.MaxValue;
            Refuse(root,"finite but unsupported extreme scalar refused by law");
        }
        private static void CoordinateType()
        {
            var root=Record();
            Pin(root)["anchor"].AsObject()["x"]=true;
            Refuse(root,"boolean coordinate refused through argument boundary");
        }
        private static void PositionOverflow()
        {
            var root=Record();
            Electrical(root)["positions"]=long.MaxValue;
            Refuse(root,"integer overflow at topology boundary becomes argument refusal");
        }
        private static void ParseCause()
        {
            try {SwitchExperimentDocument.FromJson("{");}
            catch(ArgumentException e)
            {
                Check(e.ParamName=="json","malformed parse identifies external argument");
                Check(e.InnerException is System.Text.Json.JsonException,"parse cause retained for diagnostics");
                return;
            }
            Check(false,"malformed parse must refuse");
        }
        private static void ShapeCause()
        {
            var root=Record();
            Setting(root)["value"]=true;
            try {SwitchExperimentDocument.FromJson(root.ToJsonString());}
            catch(ArgumentException e)
            {
                Check(e.ParamName=="json","wrong numeric shape identifies external argument");
                Check(e.InnerException!=null,"wrong shape preserves original conversion cause");
                return;
            }
            Check(false,"wrong scalar shape must refuse");
        }
        private static void CallerUnchanged()
        {
            var source=Document();
            string before=source.ToJson();
            Reject(()=>SwitchExperimentDocument.FromJson("{"),"unrelated malformed import refused");
            Check(source.ToJson()==before,"failed import cannot mutate existing retained document");
        }
        private static void Recovery()
        {
            Reject(()=>SwitchExperimentDocument.FromJson("true"),"bad intermediate root refused");
            var next=SwitchExperimentDocument.FromJson(Document().ToJson());
            Check(next.Assembly.Electrical.PoleCount==1,"valid import remains available after malformed refusal");
            Check(next.Plan.Commands.Count==2,"recovery retains explicit actuation commands");
        }
    }
}
