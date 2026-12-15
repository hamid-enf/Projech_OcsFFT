using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalSettingsStrictRecordTests
    {
        public static void Run()
        {
            DuplicateInitial();
            DuplicateSettings();
            DuplicateStep();
            DuplicateVersion();
            CaseDistinctInitials();
            UnknownRoot();
            WrongCaseSetting();
            NullInitialValue();
            ArrayInitialValue();
            ObjectInitialValue();
            MissingDuration();
            NullStep();
            NullDuration();
            StringPolicy();
            NullPolicy();
            OmittedLegacyPolicy();
            TooManyInitials();
            ExactIdentityLimit();
            ExactPotentialLimits();
            NegativeZero();
            NonemptyPartShape();
            MissingParts();
            NullParts();
            WrongPartsShape();
            BlankDocument();
            TrailingDocument();
            Comments();
            TrailingComma();
            LargeDocument();
            RepeatedReadIsolation();
        }
        private static string Wire() => ProjectPhysicalJson.Write(new ProjectPhysicalPartMap(),Settings(new[] {Initial("node",2)}));
        private static JsonObject Root() => JsonNode.Parse(Wire()).AsObject();
        private static JsonObject S(JsonObject root) => root["Settings"].AsObject();
        private static JsonObject I(JsonObject root) => S(root)["InitialVolts"].AsObject();
        private static void Refuse(JsonObject root,string reason) => Reject(()=>ProjectPhysicalJson.Read(root.ToJsonString()),reason);
        private static void DuplicateInitial()
        {
            string wire=Wire().Replace("\"node\": 2","\"node\": 2, \"node\": 3");
            Check(wire!=Wire(),"fixture creates duplicate initial key");
            Reject(()=>ProjectPhysicalJson.Read(wire),"duplicate initial key cannot silently last-write-win");
            Check(Settings(new[] {Initial("node",2)}).Initial(new NetId("node"))==2,"duplicate import cannot alter separate source settings");
        }
        private static void DuplicateSettings()
        {
            string wire=Wire().Replace("\"Settings\":", "\"Settings\": null, \"Settings\":");
            Check(wire!=Wire(),"fixture creates duplicate settings authority");
            Reject(()=>ProjectPhysicalJson.Read(wire),"duplicate settings authority refused even when last value valid");
        }
        private static void DuplicateStep()
        {
            string wire=Wire().Replace("\"Step\":", "\"Step\": 0.00002, \"Step\":");
            Check(wire!=Wire(),"fixture creates duplicate timing scalar");
            Reject(()=>ProjectPhysicalJson.Read(wire),"duplicate step cannot silently choose one timing authority");
        }
        private static void DuplicateVersion()
        {
            string wire=Wire().Replace("\"Version\":", "\"Version\": 999, \"Version\":");
            Check(wire!=Wire(),"fixture creates duplicate version");
            Reject(()=>ProjectPhysicalJson.Read(wire),"duplicate version cannot hide unsupported earlier schema");
        }
        private static void CaseDistinctInitials()
        {
            var root=Root();
            I(root)["Node"]=3;
            var read=ProjectPhysicalJson.Read(root.ToJsonString());
            Check(read.settings.InitialVolts.Count==2,"strict duplicate detection remains ordinal not case-folded");
            Check(read.settings.Initial(new NetId("Node"))==3,"case-distinct imported value retains identity");
            Check(read.settings.Initial(new NetId("node"))==2,"original case imported value retained independently");
        }
        private static void UnknownRoot()
        {
            var root=Root();
            root["CompetingGraph"]=new JsonObject();
            Refuse(root,"unknown root field cannot introduce competing topology");
            Check(root.ContainsKey("CompetingGraph"),"reader cannot sanitize unknown authority in caller record");
        }
        private static void WrongCaseSetting()
        {
            var root=Root();
            S(root)["step"]=.00001;
            Refuse(root,"wrong-case setting refused rather than case-insensitive alias");
        }
        private static void NullInitialValue()
        {
            var root=Root();
            I(root)["node"]=null;
            Refuse(root,"null initial potential cannot become zero by default");
        }
        private static void ArrayInitialValue()
        {
            var root=Root();
            I(root)["node"]=new JsonArray(1,2);
            Refuse(root,"initial scalar cannot become corner array implicitly");
        }
        private static void ObjectInitialValue()
        {
            var root=Root();
            I(root)["node"]=new JsonObject {{"Typ",2}};
            Refuse(root,"initial scalar cannot become independently typed parameter object implicitly");
        }
        private static void MissingDuration()
        {
            var root=Root();
            Check(S(root).Remove("Duration"),"fixture removes duration");
            Refuse(root,"missing required duration refused");
        }
        private static void NullStep()
        {
            var root=Root();
            S(root)["Step"]=null;
            Refuse(root,"null step cannot infer clock configuration");
        }
        private static void NullDuration()
        {
            var root=Root();
            S(root)["Duration"]=null;
            Refuse(root,"null duration cannot infer run extent");
        }
        private static void StringPolicy()
        {
            var root=Root();
            S(root)["UseNominalInfrastructure"]="true";
            Refuse(root,"quoted nominal policy cannot be coerced");
        }
        private static void NullPolicy()
        {
            var root=Root();
            S(root)["UseNominalInfrastructure"]=null;
            Refuse(root,"null nominal policy cannot silently enable infrastructure");
        }
        private static void OmittedLegacyPolicy()
        {
            var root=Root();
            Check(S(root).Remove("UseNominalInfrastructure"),"fixture creates older absent optional policy");
            var read=ProjectPhysicalJson.Read(root.ToJsonString());
            Check(!read.settings.UseNominalInfrastructure,"legacy absent optional policy defaults conservatively off");
            Check(read.settings.Initial(new NetId("node"))==2,"legacy optional policy handling retains explicit initial");
        }
        private static void TooManyInitials()
        {
            var root=Root();
            I(root).Clear();
            for(int n=0;n<65;n++) I(root)["net."+n]=n;
            Refuse(root,"portable initial inventory above nodal budget refused");
            Check(I(root).Count==65,"reader cannot silently truncate caller inventory");
        }
        private static void ExactIdentityLimit()
        {
            var root=Root();
            I(root).Clear();
            string id=new string('x',300);
            I(root)[id]=2;
            var read=ProjectPhysicalJson.Read(root.ToJsonString());
            Check(read.settings.InitialVolts.Keys.Single()==id,"exact portable identity budget accepted without truncation");
            Check(read.settings.Initial(new NetId(id))==2,"maximum identity resolves typed initial lookup");
        }
        private static void ExactPotentialLimits()
        {
            var root=Root();
            I(root)["lower"]=-1000;
            I(root)["upper"]=1000;
            var read=ProjectPhysicalJson.Read(root.ToJsonString());
            Check(read.settings.Initial(new NetId("lower"))== -1000,"portable lower potential support inclusive");
            Check(read.settings.Initial(new NetId("upper"))==1000,"portable upper potential support inclusive");
        }
        private static void NegativeZero()
        {
            var root=Root();
            I(root)["node"]=-0.0;
            var read=ProjectPhysicalJson.Read(root.ToJsonString());
            Check(read.settings.InitialVolts.ContainsKey("node"),"signed zero remains explicit initial record");
            Check(read.settings.Initial(new NetId("node"))==0,"signed zero electrically equals supported zero reference convention");
        }
        private static void NonemptyPartShape()
        {
            var root=Root();
            root["Parts"].AsArray().Add(new JsonObject());
            Refuse(root,"empty retained part row cannot infer owner/construction");
        }
        private static void MissingParts()
        {
            var root=Root();
            Check(root.Remove("Parts"),"fixture removes required parts inventory");
            Refuse(root,"missing parts inventory cannot be inferred empty");
        }
        private static void NullParts()
        {
            var root=Root();
            root["Parts"]=null;
            Refuse(root,"null parts inventory refused");
        }
        private static void WrongPartsShape()
        {
            var root=Root();
            root["Parts"]=new JsonObject();
            Refuse(root,"parts cannot be object in place of explicit ordered rows");
        }
        private static void BlankDocument()
        {
            Reject(()=>ProjectPhysicalJson.Read(null),"null physical settings document refused");
            Reject(()=>ProjectPhysicalJson.Read(""),"empty physical settings document refused");
            Reject(()=>ProjectPhysicalJson.Read(" \n\t"),"blank physical settings document refused");
        }
        private static void TrailingDocument()
        {
            string wire=Wire()+" {}";
            Reject(()=>ProjectPhysicalJson.Read(wire),"second trailing JSON authority refused");
            Check(ProjectPhysicalJson.Read(Wire()).settings.InitialVolts.Count==1,"valid document remains readable after malformed refusal");
        }
        private static void Comments()
        {
            string wire=Wire().Replace("{","{/* invented fallback */",StringComparison.Ordinal);
            Reject(()=>ProjectPhysicalJson.Read(wire),"comments cannot smuggle nonstandard physical settings JSON");
        }
        private static void TrailingComma()
        {
            string wire=Wire().Replace("\"node\": 2","\"node\": 2,");
            Check(wire!=Wire(),"fixture creates trailing initial dictionary comma");
            Reject(()=>ProjectPhysicalJson.Read(wire),"trailing commas refused by strict physical settings grammar");
        }
        private static void LargeDocument()
        {
            string wire=new string(' ',4194305);
            Reject(()=>ProjectPhysicalJson.Read(wire),"oversized physical settings document refused before parse");
        }
        private static void RepeatedReadIsolation()
        {
            string wire=Wire();
            var first=ProjectPhysicalJson.Read(wire);
            var second=ProjectPhysicalJson.Read(wire);
            Check(!ReferenceEquals(first.settings,second.settings),"independent reads do not share settings instance");
            Check(!ReferenceEquals(first.parts,second.parts),"independent reads do not share mutable retained part map");
            var updated=first.settings.WithInitial(new NetId("node"),3);
            Check(second.settings.Initial(new NetId("node"))==2,"editing first imported settings cannot change second read");
            Check(updated.Initial(new NetId("node"))==3,"explicit functional edit adopted only by returned settings");
            Check(ProjectPhysicalJson.Write(second.parts,second.settings)==wire,"independent read remains canonically unchanged");
        }
    }
}
